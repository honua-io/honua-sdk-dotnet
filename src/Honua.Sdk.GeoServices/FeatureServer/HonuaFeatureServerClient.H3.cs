// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Aggregates layer features into H3 hexagonal grid cells with optional filtering, k-ring expansion, and statistics.</summary>
    public async Task<FeatureServerQueryResponse> QueryH3Async(
        string serviceId,
        int layerId,
        FeatureServerH3Params query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);
        ValidateH3Params(query);

        var parameters = BuildH3Params(query);
        var basePath = $"{ServicePath(serviceId)}/{layerId}/queryH3";
        var url = basePath + BuildQueryString(parameters);
        var body = url.Length > PostFallbackThreshold
            ? await PostQueryAsync(basePath, parameters, cancellationToken).ConfigureAwait(false)
            : await GetStringAsync(url, cancellationToken).ConfigureAwait(false);

        return DeserializeQueryResponse(body);
    }

    private static void ValidateH3Params(FeatureServerH3Params query)
    {
        if (query.Resolution is < FeatureServerH3Params.MinResolution or > FeatureServerH3Params.MaxResolution)
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query.Resolution,
                $"H3 resolution must be between {FeatureServerH3Params.MinResolution} and {FeatureServerH3Params.MaxResolution}.");
        }

        if (query.KRingDistance is { } kRing && (kRing < 0 || kRing > FeatureServerH3Params.MaxKRingDistance))
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                kRing,
                $"H3 kRingDistance must be between 0 and {FeatureServerH3Params.MaxKRingDistance}.");
        }
    }

    private static List<(string Key, string? Value)> BuildH3Params(FeatureServerH3Params query)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("f", "json"),
            ("resolution", query.Resolution.ToString(CultureInfo.InvariantCulture))
        };

        if (!string.IsNullOrWhiteSpace(query.Where))
        {
            parameters.Add(("where", query.Where));
        }

        if (query.KRingDistance is { } kRing)
        {
            parameters.Add(("kRingDistance", kRing.ToString(CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrWhiteSpace(query.OutStatistics))
        {
            parameters.Add(("outStatistics", query.OutStatistics));
        }

        if (!string.IsNullOrWhiteSpace(query.Token))
        {
            parameters.Add(("token", query.Token));
        }

        return parameters;
    }
}
