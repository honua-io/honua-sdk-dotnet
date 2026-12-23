// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    /// <summary>Creates a new feature item in an OGC API Features collection.</summary>
    public Task<OgcFeature> CreateItemAsync(string collectionId, OgcFeature feature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(feature);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items?f=json";
        return SendFeatureAsync(HttpMethod.Post, url, feature, cancellationToken);
    }

    /// <summary>Replaces an existing feature item in an OGC API Features collection.</summary>
    public Task<OgcFeature> UpdateItemAsync(
        string collectionId, string featureId, OgcFeature feature, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(featureId);
        ArgumentNullException.ThrowIfNull(feature);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(featureId, nameof(featureId))}?f=json";
        return SendFeatureAsync(HttpMethod.Put, url, feature, cancellationToken);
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

    /// <summary>Applies provider-neutral add, update, patch, and delete edits sequentially to an OGC collection.</summary>
    public async Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var collectionId = GetEditCollectionId(request);
        EnsureSupportedEditRequest(request);

        var addResults = await ApplyEditBatchAsync(request.Adds, (item, ct) => ApplyAddAsync(collectionId, item, ct), cancellationToken).ConfigureAwait(false);
        var updateResults = await ApplyEditBatchAsync(request.Updates, (item, ct) => ApplyUpdateAsync(collectionId, item, ct), cancellationToken).ConfigureAwait(false);
        var patchResults = await ApplyEditBatchAsync(request.Patches, (item, ct) => ApplyPatchAsync(collectionId, item, ct), cancellationToken).ConfigureAwait(false);
        var deleteResults = await ApplyEditBatchAsync(ResolveDeleteIds(request), (id, ct) => ApplyDeleteAsync(collectionId, id, ct), cancellationToken).ConfigureAwait(false);

        return new FeatureEditResponse
        {
            ProviderName = ProviderName,
            AddResults = addResults,
            UpdateResults = updateResults,
            PatchResults = patchResults,
            DeleteResults = deleteResults
        };
    }

    private static async Task<List<FeatureEditResult>> ApplyEditBatchAsync<TItem>(
        IReadOnlyList<TItem> items,
        Func<TItem, CancellationToken, Task<FeatureEditResult>> apply,
        CancellationToken cancellationToken)
    {
        var results = new List<FeatureEditResult>(items.Count);
        foreach (var item in items)
        {
            results.Add(await apply(item, cancellationToken).ConfigureAwait(false));
        }

        return results;
    }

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
            request.Patches.Count +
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

        foreach (var patch in request.Patches)
        {
            _ = ResolveFeatureId(patch);
            if (patch.Patch.ValueKind == JsonValueKind.Undefined)
            {
                throw new ArgumentException("OGC API Features patches require a JSON Merge Patch payload.", nameof(request));
            }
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
            return BuildSuccessEditResult(response, ResolveOptionalFeatureId(feature));
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return ToFeatureEditResult(feature, ex);
        }
    }

    private async Task<FeatureEditResult> ApplyUpdateAsync(string collectionId, FeatureEditFeature feature, CancellationToken cancellationToken)
    {
        var featureId = ResolveFeatureId(feature);

        try
        {
            var response = await UpdateItemAsync(collectionId, featureId, ToOgcFeature(feature, featureId), cancellationToken).ConfigureAwait(false);
            return BuildSuccessEditResult(response, ResolveOptionalFeatureId(feature));
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return ToFeatureEditResult(feature, ex);
        }
    }

    private async Task<FeatureEditResult> ApplyPatchAsync(string collectionId, FeatureEditPatch patch, CancellationToken cancellationToken)
    {
        var featureId = ResolveFeatureId(patch);

        try
        {
            var response = await PatchItemAsync(collectionId, featureId, patch.Patch, cancellationToken).ConfigureAwait(false);
            return BuildSuccessEditResult(response, ResolveOptionalFeatureId(patch));
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return ToFeatureEditResult(patch, ex);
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

    private static OgcFeature ToOgcFeature(FeatureEditFeature feature, string? featureId = null)
    {
        var id = featureId ?? ResolveOptionalFeatureId(feature);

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

    private static string ResolveFeatureId(FeatureEditPatch patch)
        => ResolveOptionalFeatureId(patch) ??
           throw new ArgumentException("OGC API Features patches require FeatureEditPatch.Id or ObjectId.");

    private static string? ResolveOptionalFeatureId(FeatureEditFeature feature)
        => !string.IsNullOrWhiteSpace(feature.Id)
            ? feature.Id
            : feature.ObjectId?.ToString(CultureInfo.InvariantCulture);

    private static string? ResolveOptionalFeatureId(FeatureEditPatch patch)
        => !string.IsNullOrWhiteSpace(patch.Id)
            ? patch.Id
            : patch.ObjectId?.ToString(CultureInfo.InvariantCulture);

    private static List<string> ResolveDeleteIds(FeatureEditRequest request)
    {
        var ids = new List<string>(request.DeleteIds);
        ids.AddRange(request.DeleteObjectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        return ids;
    }

    private static FeatureEditResult BuildSuccessEditResult(OgcFeature response, string? fallbackId)
    {
        var id = response.Id.HasValue ? JsonElementToString(response.Id.Value) : fallbackId;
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

    private static FeatureEditResult ToFeatureEditResult(FeatureEditPatch patch, HonuaHttpException exception)
        => new()
        {
            Id = ResolveOptionalFeatureId(patch),
            ObjectId = patch.ObjectId,
            Succeeded = false,
            Error = ToFeatureEditError(exception)
        };

    private static bool IsAnswer(HonuaHttpException exception)
        => exception.StatusCode is not null || exception.FailureKind == HonuaFailureKind.InvalidResponse;

    private static FeatureEditError ToFeatureEditError(HonuaHttpException exception)
        => new()
        {
            Code = exception.HttpStatus,
            CommitUnknown = exception.WriteMayHaveCommitted,
            Message = exception.Message,
            Details = exception.ResponseBody
        };
}
