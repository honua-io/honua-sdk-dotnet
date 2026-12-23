// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Catalogs.Records.Models;

namespace Honua.Sdk.Catalogs.Records;

/// <summary>
/// HTTP client implementation for the Honua OGC API Records public catalog API.
/// </summary>
public sealed class HonuaOgcRecordsClient : IHonuaOgcRecordsClient
{
    private const string BasePath = "/ogc/records";

    /// <summary>
    /// Safety cap on the number of pages auto-pagination will fetch before throwing,
    /// guarding against servers that emit self-referential or cyclic next-links.
    /// </summary>
    private const int MaxAutoPages = 100;

    private readonly HttpClient _http;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaOgcRecordsClient"/> class.
    /// </summary>
    public HonuaOgcRecordsClient(HttpClient httpClient)
    {
        _http = httpClient;
    }

    /// <inheritdoc />
    public async Task<OgcRecordsLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath}?f=json", cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecordsLandingPage, "Records landing page");
    }

    /// <inheritdoc />
    public async Task<OgcRecordsConformance> GetConformanceAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath}/conformance?f=json", cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecordsConformance, "Records conformance");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<OgcRecordsCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath}/collections?f=json", cancellationToken).ConfigureAwait(false);
        var response = HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecordsCollectionsResponse, "Records collections");
        return response.Collections?.AsReadOnly() ?? (IReadOnlyList<OgcRecordsCollection>)[];
    }

    /// <inheritdoc />
    public async Task<OgcRecordsCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecordsCollection, "Records collection");
    }

    /// <inheritdoc />
    public async Task<OgcRecordCollection> GetRecordsAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items{BuildQueryString(query)}";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecordCollection, "Records response");
    }

    /// <inheritdoc />
    public Task<OgcRecordCollection> SearchAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default)
        => GetRecordsAsync(collectionId, query, cancellationToken);

    /// <inheritdoc />
    public async Task<OgcRecord> GetRecordAsync(
        string collectionId,
        string recordId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(recordId, nameof(recordId))}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecord, "Record detail");
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<OgcRecordCollection> GetRecordsPagesAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);

        var page = await GetRecordsAsync(collectionId, query, cancellationToken).ConfigureAwait(false);
        yield return page;

        var visitedHrefs = new HashSet<string>(StringComparer.Ordinal);
        var pageCount = 0;
        while (pageCount < MaxAutoPages)
        {
            var nextLink = page.Links?.FirstOrDefault(static link =>
                string.Equals(link.Rel, "next", StringComparison.OrdinalIgnoreCase));

            if (nextLink is null || string.IsNullOrWhiteSpace(nextLink.Href))
            {
                yield break;
            }

            NextLinkOriginValidator.EnsureSameOrigin(nextLink.Href, _http.BaseAddress);

            // A next-link that points back to a page already fetched (or to itself) would
            // loop forever. Track visited hrefs and stop on a repeat.
            if (!visitedHrefs.Add(nextLink.Href))
            {
                yield break;
            }

            var body = await GetStringAsync(nextLink.Href, cancellationToken).ConfigureAwait(false);
            page = HonuaResponseReader.Default.Read(body, OgcRecordsJsonContext.Default.OgcRecordCollection, "paged Records response");

            pageCount++;

            // Do NOT terminate just because this page returned zero records: an OGC API
            // Records server may emit an empty intermediate page that still advertises a
            // rel=next link, and stopping here would silently drop the remaining records.
            // Continuation is governed solely by the next link (its absence ends paging at the
            // top of the loop), the visited-href set, and the MaxAutoPages guard. This matches
            // the OGC Features client, which evaluates the continuation signal before its
            // empty-page check.
            if (page.Records is not (null or { Count: 0 }))
            {
                yield return page;
            }
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). " +
            "Use manual paging with GetRecordsAsync for larger result sets.");
    }

    /// <inheritdoc />
    public async Task<JsonDocument> GetRecordsJsonAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items{BuildQueryString(query)}";
        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.ReadDocument(body, "Records response");
    }

    /// <inheritdoc />
    public async Task<JsonDocument> GetRecordJsonAsync(
        string collectionId,
        string recordId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(recordId, nameof(recordId))}?f=json";
        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.ReadDocument(body, "Records response");
    }

    /// <inheritdoc />
    public async Task<HttpResponseMessage> GetRecordsRawAsync(
        string collectionId,
        OgcRecordsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items{BuildQueryString(query)}";
        return await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        HttpProblemResponse.EnsureSuccess(response, body, "OGC Records request failed");
        return body;
    }

    private static string BuildQueryString(OgcRecordsQuery? query)
    {
        if (query is null)
        {
            return "?f=json";
        }

        var parameters = new List<(string Key, string? Value)>
        {
            ("f", FormatToString(query.Format)),
        };

        if (query.Limit.HasValue)
            parameters.Add(("limit", query.Limit.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.Offset.HasValue)
            parameters.Add(("offset", query.Offset.Value.ToString(CultureInfo.InvariantCulture)));

        if (query.Bbox is { Count: >= 4 })
            parameters.Add(("bbox", string.Join(",", query.Bbox.Select(static d => d.ToString(CultureInfo.InvariantCulture)))));

        if (!string.IsNullOrWhiteSpace(query.Datetime))
            parameters.Add(("datetime", query.Datetime));

        if (!string.IsNullOrWhiteSpace(query.Query))
            parameters.Add(("q", query.Query));

        if (query.Ids is { Count: > 0 })
            parameters.Add(("ids", string.Join(",", query.Ids)));

        if (query.Types is { Count: > 0 })
            parameters.Add(("type", string.Join(",", query.Types)));

        if (query.ExternalIds is { Count: > 0 })
            parameters.Add(("externalIds", string.Join(",", query.ExternalIds)));

        if (!string.IsNullOrWhiteSpace(query.Filter))
            parameters.Add(("filter", query.Filter));

        if (!string.IsNullOrWhiteSpace(query.FilterLang))
            parameters.Add(("filter-lang", query.FilterLang));

        if (!string.IsNullOrWhiteSpace(query.SortBy))
            parameters.Add(("sortby", query.SortBy));

        if (query.AdditionalParameters is { Count: > 0 })
        {
            foreach (var (key, value) in query.AdditionalParameters)
            {
                if (!string.IsNullOrWhiteSpace(key) &&
                    !parameters.Any(parameter => string.Equals(parameter.Key, key, StringComparison.OrdinalIgnoreCase)))
                {
                    parameters.Add((key, value));
                }
            }
        }

        var parts = new List<string>();
        foreach (var (key, value) in parameters)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
            }
        }

        return parts.Count > 0 ? $"?{string.Join("&", parts)}" : string.Empty;
    }

    private static string FormatToString(OgcRecordsFormat? format) => format switch
    {
        OgcRecordsFormat.Json => "json",
        OgcRecordsFormat.GeoJson => "json",
        OgcRecordsFormat.Html => "html",
        _ => "json",
    };

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);
}
