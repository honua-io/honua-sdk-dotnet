// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Geometry;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    /// <summary>Gets a page of features from an OGC API Features collection.</summary>
    public async Task<OgcFeatureCollection> GetItemsAsync(
        string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        var (page, _) = await FetchItemsPageAsync(CreateItemsUri(collectionId, query), cancellationToken).ConfigureAwait(false);
        return page;
    }

    /// <summary>Gets a single feature by ID from an OGC API Features collection.</summary>
    public async Task<OgcFeature> GetItemAsync(string collectionId, string featureId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        ArgumentNullException.ThrowIfNull(featureId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(featureId, nameof(featureId))}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, OgcFeaturesJsonContext.Default.OgcFeature)
            ?? throw new HonuaOgcFeaturesException(HttpStatusCode.OK, "Failed to deserialize feature.", body);
    }

    /// <summary>Streams feature collection pages automatically by following rel=next links.</summary>
    public async IAsyncEnumerable<OgcFeatureCollection> GetItemsPagesAsync(
        string collectionId, OgcItemsParams? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);

        var requestUri = CreateItemsUri(collectionId, query);
        var (page, currentUri) = await FetchItemsPageAsync(requestUri, cancellationToken).ConfigureAwait(false);
        yield return page;

        var visited = new HashSet<Uri> { requestUri, currentUri };
        var pageCount = 0;
        while (pageCount < MaxAutoPages)
        {
            var nextHref = TryGetNextLinkHref(page);
            if (nextHref is null)
            {
                yield break;
            }

            var nextUri = ResolveNextLink(currentUri, nextHref);
            if (!visited.Add(nextUri))
            {
                yield break;
            }

            (page, currentUri) = await FetchItemsPageAsync(nextUri, cancellationToken).ConfigureAwait(false);
            if (currentUri != nextUri && !visited.Add(currentUri))
            {
                yield break;
            }

            pageCount++;

            if (page.Features is not (null or { Count: 0 }))
            {
                yield return page;
            }
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). " +
            "Use manual paging with GetItemsAsync for larger result sets.");
    }

    /// <summary>Gets collection items as an unbuffered raw HTTP response for caller-managed streaming.</summary>
    public async Task<HttpResponseMessage> GetItemsRawAsync(
        string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        var requestUri = CreateItemsUri(collectionId, query);
        var acceptMediaType = GetAcceptMediaType(query?.Format);

        if (acceptMediaType is not null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(acceptMediaType));
            return await _http.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }

        return await _http.GetAsync(
            requestUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets collection items and decodes them into a unified vector payload feature set.</summary>
    public async Task<VectorPayloadFeatureSet> GetItemsVectorAsync(
        string collectionId,
        OgcItemsParams? query = null,
        VectorPayloadFormat? format = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);

        var vectorFormat = format ?? OgcFeaturesVectorFormats.FromOgcFeaturesFormat(query?.Format);
        var protocolFormat = OgcFeaturesVectorFormats.ToOgcFeaturesFormat(vectorFormat);
        var vectorQuery = (query ?? new OgcItemsParams()) with { Format = protocolFormat };
        using var response = await _http.GetAsync(
            CreateItemsUri(collectionId, vectorQuery), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, body);
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await VectorPayloadReaders.ReadAsync(
            stream, vectorFormat, OgcFeaturesVectorFormats.ReadOptionsFor(response, query), cancellationToken).ConfigureAwait(false);
    }

    private static string? TryGetNextLinkHref(OgcFeatureCollection page)
    {
        var nextLink = page.Links?.FirstOrDefault(l =>
            string.Equals(l.Rel, "next", StringComparison.OrdinalIgnoreCase));
        return nextLink is null || string.IsNullOrEmpty(nextLink.Href) ? null : nextLink.Href;
    }

    private Uri CreateItemsUri(string collectionId, OgcItemsParams? query)
        => CreateRequestUri($"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items{BuildQueryString(query)}");

    private async Task<(OgcFeatureCollection Page, Uri EffectiveUri)> FetchItemsPageAsync(
        Uri requestUri, CancellationToken cancellationToken)
    {
        var (body, effectiveUri) = await GetPageAsync(requestUri, cancellationToken).ConfigureAwait(false);
        var page = JsonSerializer.Deserialize(body, OgcFeaturesJsonContext.Default.OgcFeatureCollection)
            ?? throw new HonuaOgcFeaturesException(HttpStatusCode.OK, "Failed to deserialize items.", body);
        return (page, effectiveUri);
    }

    private static string BuildQueryString(OgcItemsParams? query)
    {
        if (query is null)
        {
            return "?f=json";
        }

        var parameters = new List<(string Key, string? Value)>
        {
            ("f", FormatToString(query.Format)),
        };

        AddItemsPagingAndSpatialParams(parameters, query);
        AddItemsFilterAndProjectionParams(parameters, query);
        return FormatQueryParameters(parameters);
    }

    private static void AddItemsPagingAndSpatialParams(
        List<(string Key, string? Value)> parameters, OgcItemsParams query)
    {
        if (query.Limit.HasValue)
            parameters.Add(("limit", query.Limit.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.Offset.HasValue)
            parameters.Add(("offset", query.Offset.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.Bbox is { Count: > 0 })
            parameters.Add(("bbox", FormatBbox(query.Bbox)));

        if (CrsRequestText.ToOgcUri(query.BboxCrs) is { } bboxCrs)
            parameters.Add(("bbox-crs", bboxCrs));

        if (CrsRequestText.ToOgcUri(query.Crs) is { } crs)
            parameters.Add(("crs", crs));

        if (query.Datetime is not null)
            parameters.Add(("datetime", query.Datetime));
    }

    private static void AddItemsFilterAndProjectionParams(
        List<(string Key, string? Value)> parameters, OgcItemsParams query)
    {
        if (query.Filter is not null)
            parameters.Add(("filter", query.Filter));

        if (query.FilterLang is not null)
            parameters.Add(("filter-lang", query.FilterLang));

        if (CrsRequestText.ToOgcUri(query.FilterCrs) is { } filterCrs)
            parameters.Add(("filter-crs", filterCrs));

        if (query.Ids is { Count: > 0 })
            parameters.Add(("ids", string.Join(",", query.Ids)));

        if (query.Properties is not null)
            parameters.Add(("properties", query.Properties));

        if (query.Sortby is not null)
            parameters.Add(("sortby", query.Sortby));
    }

    private static string FormatQueryParameters(List<(string Key, string? Value)> parameters)
    {
        var parts = new List<string>();
        foreach (var (key, value) in parameters)
        {
            if (!string.IsNullOrEmpty(value))
            {
                parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
            }
        }

        return parts.Count > 0 ? $"?{string.Join("&", parts)}" : string.Empty;
    }

    private static string FormatToString(OgcFeaturesFormat? format) => format switch
    {
        OgcFeaturesFormat.GeoJson => "json",
        OgcFeaturesFormat.Json => "json",
        OgcFeaturesFormat.Html => "html",
        OgcFeaturesFormat.Gml => "gml",
        OgcFeaturesFormat.Csv => "csv",
        OgcFeaturesFormat.FlatGeobuf => "flatgeobuf",
        OgcFeaturesFormat.Parquet => "parquet",
        OgcFeaturesFormat.Arrow => "arrow",
        _ => "json",
    };

    internal static string FormatBbox(IReadOnlyList<double> bbox)
    {
        ArgumentNullException.ThrowIfNull(bbox);
        EnsureValidBboxDimensionsAndValues(bbox);
        EnsureValidBboxOrder(bbox);
        return string.Join(",", bbox.Select(static d => d.ToString(CultureInfo.InvariantCulture)));
    }

    private static void EnsureValidBboxDimensionsAndValues(IReadOnlyList<double> bbox)
    {
        if (bbox.Count is not (4 or 6))
        {
            throw new ArgumentException("Bounding box must contain 4 (2D) or 6 (3D) finite coordinates.", nameof(bbox));
        }

        for (var i = 0; i < bbox.Count; i++)
        {
            if (!double.IsFinite(bbox[i]))
            {
                throw new ArgumentException("Bounding box coordinates must be finite numbers.", nameof(bbox));
            }
        }
    }

    private static void EnsureValidBboxOrder(IReadOnlyList<double> bbox)
    {
        var is3D = bbox.Count == 6;
        var minX = bbox[0];
        var minY = bbox[1];
        var maxX = is3D ? bbox[3] : bbox[2];
        var maxY = is3D ? bbox[4] : bbox[3];

        if (minY > maxY)
        {
            throw new ArgumentException("Bounding box minY must be less than or equal to maxY.", nameof(bbox));
        }

        if (is3D && bbox[2] > bbox[5])
        {
            throw new ArgumentException("Bounding box minZ must be less than or equal to maxZ.", nameof(bbox));
        }

        // OGC API Features allows antimeridian-crossing geographic bounding boxes where
        // west > east within [-180, 180]. Reject inverted X bounds outside geographic longitude range.
        if (minX > maxX && (minX is < -180.0 or > 180.0 || maxX is < -180.0 or > 180.0))
        {
            throw new ArgumentException(
                "Bounding box minX must be less than or equal to maxX unless crossing the antimeridian within [-180, 180].",
                nameof(bbox));
        }
    }
}
