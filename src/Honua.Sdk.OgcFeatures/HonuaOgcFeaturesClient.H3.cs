// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    /// <summary>Aggregates collection features into H3 hexagonal grid cells at the given resolution.</summary>
    public Task<OgcFeatureCollection> QueryH3Async(
        string collectionId,
        int resolution,
        CancellationToken cancellationToken = default)
        => QueryH3Async(collectionId, new OgcH3Params { Resolution = resolution }, cancellationToken);

    /// <summary>Aggregates collection features into H3 hexagonal grid cells using typed H3 query parameters.</summary>
    public async Task<OgcFeatureCollection> QueryH3Async(
        string collectionId,
        OgcH3Params query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(query);
        ValidateH3Resolution(query.Resolution);

        var escapedId = HonuaPathSegment.Escape(collectionId, nameof(collectionId));
        var url = BuildH3Url(escapedId, query);
        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, OgcFeaturesJsonContext.Default.OgcFeatureCollection)
            ?? throw new HonuaOgcFeaturesException(HttpStatusCode.OK, "Failed to deserialize H3 feature collection.", body);
    }

    private static string BuildH3Url(string escapedCollectionId, OgcH3Params query)
    {
        var resolution = query.Resolution.ToString(CultureInfo.InvariantCulture);
        var url = $"{BasePath}/collections/{escapedCollectionId}/h3?resolution={resolution}";
        if (!string.IsNullOrWhiteSpace(query.Token))
        {
            url += $"&token={Uri.EscapeDataString(query.Token)}";
        }

        return url;
    }

    private static void ValidateH3Resolution(int resolution)
    {
        if (resolution is < OgcH3Params.MinResolution or > OgcH3Params.MaxResolution)
        {
            throw new ArgumentOutOfRangeException(
                nameof(resolution),
                resolution,
                $"H3 resolution must be between {OgcH3Params.MinResolution} and {OgcH3Params.MaxResolution}.");
        }
    }
}
