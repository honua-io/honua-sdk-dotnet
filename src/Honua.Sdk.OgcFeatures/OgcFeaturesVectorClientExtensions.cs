// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures;

/// <summary>
/// Typed vector payload helpers for OGC API Features clients.
/// </summary>
public static class OgcFeaturesVectorClientExtensions
{
    /// <summary>
    /// Gets items from a collection and parses supported vector payload formats into typed features
    /// with NetTopologySuite geometries.
    /// </summary>
    public static async Task<VectorPayloadFeatureSet> GetItemsVectorAsync(
        this IHonuaOgcFeaturesClient client,
        string collectionId,
        OgcItemsParams? query = null,
        VectorPayloadFormat? format = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (client is HonuaOgcFeaturesClient honuaClient)
        {
            return await honuaClient.GetItemsVectorAsync(collectionId, query, format, cancellationToken).ConfigureAwait(false);
        }

        var vectorFormat = format ?? OgcFeaturesVectorFormats.FromOgcFeaturesFormat(query?.Format);
        var protocolFormat = OgcFeaturesVectorFormats.ToOgcFeaturesFormat(vectorFormat);
        using var response = await client.GetItemsRawAsync(
            collectionId,
            (query ?? new OgcItemsParams()) with { Format = protocolFormat },
            cancellationToken).ConfigureAwait(false);

        // Route failures through the package error mapper so a non-Honua client surfaces the same
        // HonuaHttpException (with RFC 7807 Problem Details) as the concrete client, instead
        // of a generic HttpRequestException that would escape a catch(HonuaException) handler.
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            HonuaOgcFeaturesClient.EnsureSuccess(response, errorBody);
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await VectorPayloadReaders.ReadAsync(
            stream, vectorFormat, OgcFeaturesVectorFormats.ReadOptionsFor(response, query), cancellationToken).ConfigureAwait(false);
    }
}
