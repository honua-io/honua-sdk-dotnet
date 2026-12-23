// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    /// <summary>Creates a new feature item. The returned ID comes from the response body or its Location header, and is null when the server sends neither.</summary>
    public async Task<OgcFeature> CreateItemAsync(string collectionId, OgcFeature feature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(feature);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items?f=json";
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(url)) { Content = CreateGeoJsonContent(feature) };
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);

        var created = string.IsNullOrWhiteSpace(body) ? WithId(feature, null) : ReadEditedFeature(request, body);
        return ReadId(created) is null ? WithId(created, ResponseLocation.ReadItemId(response)) : created;
    }

    /// <summary>Replaces a whole feature item in an OGC API Features collection. Properties and geometry that the new feature leaves out are erased.</summary>
    public Task<OgcFeature> ReplaceItemAsync(
        string collectionId, string featureId, OgcFeature feature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(featureId);
        ArgumentNullException.ThrowIfNull(feature);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(featureId, nameof(featureId))}?f=json";
        return SendReplacementAsync(url, feature, cancellationToken);
    }

    /// <summary>Applies a JSON Merge Patch to an existing feature item in an OGC API Features collection.</summary>
    public Task<OgcFeature> PatchItemAsync(
        string collectionId, string featureId, JsonElement patch, CancellationToken cancellationToken = default)
    {
        return SendMergePatchAsync(PatchItemPath(collectionId, featureId) + "?f=json", featureId, patch, cancellationToken);
    }

    /// <summary>Applies a JSON Merge Patch and returns the caller-owned response document, or an empty object for an empty success.</summary>
    public async Task<JsonDocument> PatchItemDocumentAsync(OgcPatchItemRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var path = PatchItemPath(request.CollectionId, request.FeatureId);
        using var message = CreateMergePatchRequest(path, request.Patch);
        var body = await SendForBodyAsync(message, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.AnswerTo(message)
            .Interpret(body, "merge-patch response", () => JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body));
    }

    private static string PatchItemPath(string collectionId, string featureId)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(featureId);
        return $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(featureId, nameof(featureId))}";
    }

    /// <summary>Deletes a feature item from an OGC API Features collection.</summary>
    public async Task DeleteItemAsync(string collectionId, string featureId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(featureId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(featureId, nameof(featureId))}?f=json";

        using var response = await _http.DeleteAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
    }

    /// <summary>Applies provider-neutral add, update, and delete edits one at a time. If the connection is lost part way, each result says what is known about its edit; if the caller cancels, <see cref="FeatureEditCanceledException"/> carries those results.</summary>
    public async Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var collectionId = GetEditCollectionId(request);
        EnsureSupportedEditRequest(request);

        var sequence = new EditSequence(cancellationToken);
        var response = new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = await sequence.SendAsync(request.Adds.Select(add => PendingFeatureEdit(add, ct => ApplyAddAsync(collectionId, add, ct)))).ConfigureAwait(false),
            UpdateResults = await sequence.SendAsync(request.Updates.Select(update => PendingFeatureEdit(update, ct => ApplyUpdateAsync(collectionId, update, ct)))).ConfigureAwait(false),
            DeleteResults = await sequence.SendAsync(ResolveDeleteIds(request).Select(id => new PendingEdit(id, null, ct => ApplyDeleteAsync(collectionId, id, ct)))).ConfigureAwait(false),
        };
        return sequence.WasCanceled ? throw new FeatureEditCanceledException(response, cancellationToken) : response;
    }

    private static PendingEdit PendingFeatureEdit(FeatureEditFeature feature, Func<CancellationToken, Task<FeatureEditResult>> send)
        => new(ResolveOptionalFeatureId(feature), feature.ObjectId, send);

    private static string GetEditCollectionId(FeatureEditRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Source.CollectionId))
        {
            throw new ArgumentException("A collection ID is required for OGC API Features edits.", nameof(request));
        }

        return request.Source.CollectionId;
    }

    private static void EnsureSupportedEditRequest(FeatureEditRequest request)
    {
        request.ThrowIfValidateOnly("OGC API Features edits");
        if (request.ForceWrite)
        {
            throw new NotSupportedException("OGC API Features edits do not support ForceWrite.");
        }

        var operationCount = request.Adds.Count +
            request.Updates.Count +
            request.DeleteIds.Count +
            request.DeleteObjectIds.Count;
        if (operationCount == 0)
        {
            throw new ArgumentException("At least one OGC API Features edit operation is required.", nameof(request));
        }

        ValidateEditTargets(request);

        if (request.RollbackOnFailure && operationCount > 1)
        {
            throw new NotSupportedException(RollbackUnsupportedReason);
        }
    }

    private static void ValidateEditTargets(FeatureEditRequest request)
    {
        foreach (var update in request.Updates)
        {
            _ = ResolveFeatureId(update);
        }

        foreach (var deleteId in request.DeleteIds)
        {
            if (string.IsNullOrWhiteSpace(deleteId))
            {
                throw new ArgumentException("OGC API Features deletes require non-empty feature IDs.", nameof(request));
            }
        }
    }

    private async Task<FeatureEditResult> ApplyAddAsync(string collectionId, FeatureEditFeature feature, CancellationToken cancellationToken)
    {
        try
        {
            var response = await CreateItemAsync(collectionId, ToOgcFeature(feature), cancellationToken).ConfigureAwait(false);
            return response.Id is null ? CreatedWithoutId : BuildSuccessEditResult(response, fallbackId: null);
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return ToFeatureEditResult(feature, ex);
        }
    }

    private static FeatureEditResult CreatedWithoutId => new()
    {
        Error = new FeatureEditError
        {
            CommitUnknown = true,
            Message = "The server accepted the new feature without returning its ID.",
        },
    };

    private async Task<FeatureEditResult> ApplyUpdateAsync(string collectionId, FeatureEditFeature feature, CancellationToken cancellationToken)
    {
        var featureId = ResolveFeatureId(feature);

        try
        {
            var response = await PatchItemAsync(collectionId, featureId, ToMergePatch(feature), cancellationToken).ConfigureAwait(false);
            return BuildSuccessEditResult(response, ResolveOptionalFeatureId(feature));
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return ToFeatureEditResult(feature, ex);
        }
    }

    private async Task<FeatureEditResult> ApplyDeleteAsync(string collectionId, string featureId, CancellationToken cancellationToken)
    {
        try
        {
            await DeleteItemAsync(collectionId, featureId, cancellationToken).ConfigureAwait(false);
            return new FeatureEditResult
            {
                Id = featureId,
                Succeeded = true
            };
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return new FeatureEditResult
            {
                Id = featureId,
                Succeeded = false,
                Error = ToFeatureEditError(ex)
            };
        }
    }

    private static JsonElement ToMergePatch(FeatureEditFeature feature)
    {
        var patch = new Dictionary<string, JsonElement>();
        if (feature.Attributes.Count > 0)
        {
            patch["properties"] = ToJsonObject(feature.Attributes);
        }

        if (feature.Geometry is { ValueKind: not JsonValueKind.Undefined } geometry)
        {
            patch["geometry"] = geometry;
        }

        return ToJsonObject(patch);
    }

    private static JsonElement ToJsonObject(IReadOnlyDictionary<string, JsonElement> members)
        => JsonSerializer.SerializeToElement(
            new Dictionary<string, JsonElement>(members), OgcFeaturesJsonContext.Default.DictionaryStringJsonElement);

    private static OgcFeature ToOgcFeature(FeatureEditFeature feature)
    {
        var id = ResolveOptionalFeatureId(feature);

        return new OgcFeature
        {
            Id = id is null ? null : JsonSerializer.SerializeToElement(id, OgcFeaturesJsonContext.Default.String),
            Geometry = feature.Geometry.HasValue ? feature.Geometry.Value.Clone() : null,
            Properties = feature.Attributes.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone())
        };
    }

    private static string ResolveFeatureId(FeatureEditFeature feature)
        => ResolveOptionalFeatureId(feature) ??
           throw new ArgumentException("OGC API Features updates require FeatureEditFeature.Id or ObjectId.");

    private static string? ResolveOptionalFeatureId(FeatureEditFeature feature)
        => !string.IsNullOrWhiteSpace(feature.Id)
            ? feature.Id
            : feature.ObjectId?.ToString(CultureInfo.InvariantCulture);

    private static List<string> ResolveDeleteIds(FeatureEditRequest request)
    {
        var ids = new List<string>(request.DeleteIds);
        ids.AddRange(request.DeleteObjectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return ids;
    }

    private static string? ReadId(OgcFeature feature)
        => feature.Id is { } id && JsonElementToString(id) is { Length: > 0 } text ? text : null;

    private static FeatureEditResult BuildSuccessEditResult(OgcFeature response, string? fallbackId)
    {
        var id = ReadId(response) ?? fallbackId;
        return new FeatureEditResult
        {
            Id = id,
            ObjectId = long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId) ? objectId : null,
            Succeeded = true
        };
    }

    private static FeatureEditResult ToFeatureEditResult(FeatureEditFeature feature, HonuaHttpException exception)
        => new()
        {
            Id = ResolveOptionalFeatureId(feature),
            ObjectId = feature.ObjectId,
            Succeeded = false,
            Error = ToFeatureEditError(exception)
        };

    private static bool IsAnswer(HonuaHttpException exception)
        => exception.StatusCode is not null || exception.FailureKind == HonuaFailureKind.InvalidResponse;

    private static FeatureEditError ToFeatureEditError(HonuaHttpException exception)
        => new()
        {
            CommitUnknown = exception.HttpStatus is null or (>= 200 and < 300) or 502 or 504,
            Code = exception.HttpStatus,
            Message = exception.Message,
            Details = exception.ResponseBody
        };
}
