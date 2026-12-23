// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    private const int MaxReplacementAttempts = 3;

    private async Task<FeatureEditResult> ApplyUpdateAsync(string collectionId, FeatureEditFeature feature, CancellationToken cancellationToken)
    {
        var update = new ItemPatch(collectionId, ResolveFeatureId(feature), ToMergePatch(feature, stored: null));
        if (!feature.Attributes.Values.Any(MergePatchReplacement.NeedsStoredValue))
        {
            return await SendUpdateAsync(update, feature, cancellationToken).ConfigureAwait(false);
        }

        // Another write can change the feature after it is read. The patch is then built again from the new version.
        for (var attempt = 1; ; attempt++)
        {
            StoredItem stored;
            try
            {
                stored = await ReadStoredItemAsync(update, cancellationToken).ConfigureAwait(false);
            }
            catch (HonuaHttpException ex) when (IsAnswer(ex))
            {
                return ToFeatureEditResult(feature, ex) with { Error = ToReadError(ex) };
            }

            var replacement = update with { Patch = ToMergePatch(feature, stored.Feature), IfMatch = stored.Version };
            var result = await SendUpdateAsync(replacement, feature, cancellationToken).ConfigureAwait(false);
            if (result.Error?.Code != (int)HttpStatusCode.PreconditionFailed || attempt == MaxReplacementAttempts)
            {
                return result;
            }
        }
    }

    private async Task<FeatureEditResult> SendUpdateAsync(ItemPatch update, FeatureEditFeature feature, CancellationToken cancellationToken)
    {
        try
        {
            var response = await SendMergePatchAsync(update, cancellationToken).ConfigureAwait(false);
            return BuildSuccessEditResult(response, ResolveOptionalFeatureId(feature));
        }
        catch (HonuaHttpException ex) when (IsAnswer(ex))
        {
            return ToFeatureEditResult(feature, ex);
        }
    }

    private async Task<StoredItem> ReadStoredItemAsync(ItemPatch update, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, CreateRequestUri(ItemPath(update.CollectionId, update.FeatureId) + "?f=json"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        try
        {
            using var response = await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken, MaxResponseBytes).ConfigureAwait(false);
            EnsureSuccess(response, body);
            var feature = HonuaResponseReader.Default.Read(body, OgcFeaturesJsonContext.Default.OgcFeature, "stored feature");
            return new StoredItem(feature, response.Headers.ETag is { IsWeak: false } version ? version : null);
        }
        catch (Exception ex) when (ex is not HonuaException && EditSequence.LostAfterSending(ex))
        {
            // Only the read was lost. This error says that no write was sent.
            throw new HonuaHttpException(
                $"The stored feature could not be read before its update: {ex.Message}", HonuaHttpFailure.FromTransport(ex, request));
        }
    }

    // A refused read refuses the update too. After any other failure the update is safe to send again.
    private static FeatureEditError ToReadError(HonuaHttpException exception) => new()
    {
        NotSent = exception.HttpStatus is not (>= 400 and < 500 and not ((int)HttpStatusCode.RequestTimeout or (int)HttpStatusCode.TooManyRequests)),
        Code = exception.HttpStatus,
        Message = $"The stored feature could not be read before its update: {exception.Message}",
        Details = exception.ResponseBody,
    };

    private static JsonElement ToMergePatch(FeatureEditFeature feature, OgcFeature? stored)
    {
        var patch = new Dictionary<string, JsonElement>();
        if (feature.Attributes.Count > 0)
        {
            patch["properties"] = ToJsonObject(feature.Attributes.ToDictionary(
                attribute => attribute.Key,
                attribute => MergePatchReplacement.Create(attribute.Value, FindProperty(stored, attribute.Key))));
        }

        if (feature.Geometry is { ValueKind: not JsonValueKind.Undefined } geometry)
        {
            patch["geometry"] = geometry;
        }

        return ToJsonObject(patch);
    }

    private static JsonElement? FindProperty(OgcFeature? stored, string name)
    {
        if (stored?.Properties is not { } properties)
        {
            return null;
        }

        return properties.TryGetValue(name, out var value)
            ? value
            : properties.Where(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase))
                .Select(property => (JsonElement?)property.Value)
                .FirstOrDefault();
    }

    private static JsonElement ToJsonObject(Dictionary<string, JsonElement> members)
        => JsonSerializer.SerializeToElement(members, OgcFeaturesJsonContext.Default.DictionaryStringJsonElement);

    private readonly record struct StoredItem(OgcFeature Feature, EntityTagHeaderValue? Version);

    private sealed record ItemPatch(string CollectionId, string FeatureId, JsonElement Patch)
    {
        public EntityTagHeaderValue? IfMatch { get; init; }
    }
}
