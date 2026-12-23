// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Catalogs.Stac.Models;

namespace Honua.Sdk.Catalogs.Stac;

/// <summary>
/// HTTP client implementation for the Honua STAC catalog and item search API.
/// </summary>
public sealed class HonuaStacClient : IHonuaStacClient
{
    private const string BasePath = "/stac";

    /// <summary>
    /// Safety cap on the number of pages auto-pagination will fetch before throwing,
    /// guarding against servers that emit self-referential or cyclic next-links.
    /// </summary>
    private const int MaxAutoPages = 100;

    private static readonly HashSet<string> RestrictedNextLinkHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization",
        "X-API-Key",
        "Cookie",
        "Host",
        "Proxy-Authorization",
    };

    private readonly HonuaRestTransport _rest;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaStacClient"/> class.
    /// </summary>
    public HonuaStacClient(HttpClient httpClient)
    {
        _rest = new HonuaRestTransport(
            httpClient, static (response, body) => HttpProblemResponse.EnsureSuccess(response, body, "STAC request failed"));
    }

    /// <inheritdoc />
    public async Task<StacLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default)
    {
        var body = await _rest.GetStringAsync(BasePath, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, StacJsonContext.Default.StacLandingPage, "STAC landing page");
    }

    /// <inheritdoc />
    public Task<StacLandingPage> GetCatalogAsync(CancellationToken cancellationToken = default)
        => GetLandingPageAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<StacCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default)
    {
        var body = await _rest.GetStringAsync($"{BasePath}/collections", cancellationToken).ConfigureAwait(false);
        var response = HonuaResponseReader.Default.Read(body, StacJsonContext.Default.StacCollectionsResponse, "STAC collections");
        return response.Collections?.AsReadOnly() ?? (IReadOnlyList<StacCollection>)[];
    }

    /// <inheritdoc />
    public async Task<StacCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}";

        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, StacJsonContext.Default.StacCollection, "STAC collection");
    }

    /// <inheritdoc />
    public async Task<StacItemCollection> GetItemsAsync(
        string collectionId,
        StacItemsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        return (await ReadItemsPageAsync(collectionId, query, cancellationToken).ConfigureAwait(false)).Items;
    }

    /// <inheritdoc />
    public async Task<StacItem> GetItemAsync(
        string collectionId,
        string itemId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(itemId, nameof(itemId))}";

        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, StacJsonContext.Default.StacItem, "STAC item detail");
    }

    /// <inheritdoc />
    public async Task<StacItemCollection> SearchAsync(
        StacSearchQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        using var request = CreateSearchRequest(query);
        return (await ReadPageAsync(request, cancellationToken).ConfigureAwait(false)).Items;
    }

    private static StacSearchRequest ToSearchRequest(StacSearchQuery query)
    {
        var request = new StacSearchRequest
        {
            Collections = query.Collections,
            Ids = query.Ids,
            Bbox = query.Bbox,
            Datetime = query.Datetime,
            Intersects = query.Intersects,
            Query = query.Query,
            Filter = query.Filter,
            FilterLang = query.FilterLang,
            Limit = query.Limit,
            Offset = query.Offset,
            Next = query.Next,
            SortBy = query.SortBy,
            Fields = query.Fields,
        };

        if (query.AdditionalParameters is { Count: > 0 })
        {
            var extra = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var pair in query.AdditionalParameters)
            {
                extra[pair.Key] = JsonSerializer.SerializeToElement(pair.Value, StacJsonContext.Default.String);
            }

            request = request with { AdditionalProperties = extra };
        }

        return request;
    }

    /// <inheritdoc />
    public async Task<StacItemCollection> PostSearchAsync(
        StacSearchRequest? request,
        CancellationToken cancellationToken = default)
    {
        using var search = CreateSearchPost(request);
        return (await ReadPageAsync(search, cancellationToken).ConfigureAwait(false)).Items;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<StacItemCollection> GetItemsPagesAsync(
        string collectionId,
        StacItemsQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);

        var (page, address) = await ReadItemsPageAsync(collectionId, query, cancellationToken).ConfigureAwait(false);
        yield return page;

        var visitedPages = new HashSet<Uri>();
        var pageCount = 0;
        while (pageCount < MaxAutoPages)
        {
            var nextLink = FindNextLink(page);
            if (nextLink is null)
            {
                yield break;
            }

            var nextPage = _rest.FollowLink(address, nextLink.Href);
            if (!visitedPages.Add(nextPage))
            {
                yield break;
            }

            (page, address) = await ReadPageAsync(nextPage, cancellationToken).ConfigureAwait(false);

            pageCount++;

            // Do NOT terminate just because this page returned zero features: a STAC API
            // server may emit an empty intermediate page that still advertises a rel=next
            // link, and stopping here would silently drop the remaining items. Continuation
            // is governed solely by the next link (its absence ends paging at the top of the
            // loop), the visited-page set, and the MaxAutoPages guard. This matches the OGC
            // Features client, which evaluates the continuation signal before its empty-page
            // check.
            if (page.Features is not (null or { Count: 0 }))
            {
                yield return page;
            }
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). " +
            "Use manual paging with GetItemsAsync for larger result sets.");
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<StacItemCollection> SearchPagesAsync(
        StacSearchQuery? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var request = CreateSearchRequest(query);
        var page = await ReadPageAsync(request, cancellationToken).ConfigureAwait(false);
        var original = query is null ? new StacSearchRequest() : ToSearchRequest(query);
        await foreach (var result in ReadSearchPagesAsync(page, original, cancellationToken).ConfigureAwait(false))
        {
            yield return result;
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<StacItemCollection> PostSearchPagesAsync(
        StacSearchRequest? request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var original = request ?? new StacSearchRequest();
        using var search = CreateSearchPost(original);
        var page = await ReadPageAsync(search, cancellationToken).ConfigureAwait(false);
        await foreach (var result in ReadSearchPagesAsync(page, original, cancellationToken).ConfigureAwait(false))
        {
            yield return result;
        }
    }

    private async IAsyncEnumerable<StacItemCollection> ReadSearchPagesAsync(
        StacPage firstPage,
        StacSearchRequest original,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var requestBody = JsonSerializer.SerializeToElement(original, StacJsonContext.Default.StacSearchRequest);
        var (page, address) = firstPage;
        yield return page;

        var visitedLinks = new HashSet<string>(StringComparer.Ordinal);
        var pageCount = 0;
        while (pageCount < MaxAutoPages)
        {
            var nextLink = FindNextLink(page);
            if (nextLink is null)
            {
                yield break;
            }

            var isPost = string.Equals(nextLink.Method, "POST", StringComparison.OrdinalIgnoreCase);
            JsonElement? mergedBody = isPost
                ? ResolvePostNextLinkBody(nextLink, requestBody)
                : null;
            var nextPage = _rest.FollowLink(address, nextLink.Href);
            if (!visitedLinks.Add(BuildVisitedLinkKey(isPost ? "POST" : "GET", nextPage.AbsoluteUri, mergedBody)))
            {
                yield break;
            }

            using var request = CreateNextRequest(nextPage, nextLink, mergedBody);
            (page, address) = await ReadPageAsync(request, cancellationToken).ConfigureAwait(false);

            pageCount++;

            if (page.Features is not (null or { Count: 0 }))
            {
                yield return page;
            }
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). " +
            "Use manual paging with SearchAsync or PostSearchAsync for larger result sets.");
    }

    /// <inheritdoc />
    public async Task<JsonDocument> GetItemsJsonAsync(
        string collectionId,
        StacItemsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var body = await _rest.GetStringAsync(ItemsPath(collectionId, query), cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.ReadDocument(body, "STAC response");
    }

    /// <inheritdoc />
    public async Task<JsonDocument> GetItemJsonAsync(
        string collectionId,
        string itemId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items/{HonuaPathSegment.Escape(itemId, nameof(itemId))}";
        var body = await _rest.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.ReadDocument(body, "STAC response");
    }

    /// <inheritdoc />
    public async Task<JsonDocument> SearchJsonAsync(
        StacSearchQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        using var request = CreateSearchRequest(query);
        return await ReadJsonAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<JsonDocument> PostSearchJsonAsync(
        StacSearchRequest? request,
        CancellationToken cancellationToken = default)
    {
        using var search = CreateSearchPost(request);
        return await ReadJsonAsync(search, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HttpResponseMessage> GetItemsRawAsync(
        string collectionId,
        StacItemsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        return await _rest.GetAsync(ItemsPath(collectionId, query), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HttpResponseMessage> SearchRawAsync(
        StacSearchQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        using var request = CreateSearchRequest(query);
        return await _rest.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private Task<StacPage> ReadItemsPageAsync(string collectionId, StacItemsQuery? query, CancellationToken cancellationToken) =>
        ReadPageAsync(new Uri(ItemsPath(collectionId, query), UriKind.Relative), cancellationToken);

    private async Task<StacPage> ReadPageAsync(Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        return await ReadPageAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<StacPage> ReadPageAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var document = await _rest.SendForDocumentAsync(request, cancellationToken).ConfigureAwait(false);
        var items = HonuaResponseReader.Default.Read(document.Body, StacJsonContext.Default.StacItemCollection, "STAC items response");
        return new StacPage(items, document.Address);
    }

    private async Task<JsonDocument> ReadJsonAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var document = await _rest.SendForDocumentAsync(request, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.ReadDocument(document.Body, "STAC response");
    }

    private static string ItemsPath(string collectionId, StacItemsQuery? query) =>
        $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items{BuildQueryString(query)}";

    // A GET search may ignore the intersects filter and return every item, so that filter is sent with POST.
    private static HttpRequestMessage CreateSearchRequest(StacSearchQuery? query) => query?.Intersects is null
        ? new HttpRequestMessage(HttpMethod.Get, new Uri($"{BasePath}/search{BuildQueryString(query)}", UriKind.Relative))
        : CreateSearchPost(ToSearchRequest(query));

    private static HttpRequestMessage CreateSearchPost(StacSearchRequest? search) => CreatePost(
        new Uri($"{BasePath}/search", UriKind.Relative),
        JsonSerializer.SerializeToUtf8Bytes(search ?? new StacSearchRequest(), StacJsonContext.Default.StacSearchRequest));

    private static HttpRequestMessage CreateNextRequest(Uri nextPage, StacLink nextLink, JsonElement? mergedBody)
    {
        if (mergedBody is not { } body)
        {
            return new HttpRequestMessage(HttpMethod.Get, nextPage);
        }

        var request = CreatePost(nextPage, JsonSerializer.SerializeToUtf8Bytes(body, StacJsonContext.Default.JsonElement));
        var allowedHeaders = nextLink.Headers?.Where(
            static header => !string.IsNullOrWhiteSpace(header.Key) && !RestrictedNextLinkHeaders.Contains(header.Key.Trim()));
        foreach (var (name, value) in allowedHeaders ?? [])
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return request;
    }

    private static HttpRequestMessage CreatePost(Uri address, byte[] json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new ByteArrayContent(json) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.MarkRead();
        return request;
    }

    private sealed record StacPage(StacItemCollection Items, Uri Address);

    private static JsonElement ResolvePostNextLinkBody(StacLink nextLink, JsonElement originalBody)
    {
        // STAC API pagination: a POST next-link's body should be merged onto the original
        // request body (link members override). The default merge behavior is to merge unless
        // the link explicitly sets merge:false.
        return nextLink.Merge == false
            ? nextLink.Body ?? originalBody
            : MergeJsonObjects(originalBody, nextLink.Body);
    }

    private static string BuildVisitedLinkKey(string method, string href, JsonElement? body)
    {
        if (!body.HasValue)
        {
            return $"{method}\0{href}";
        }

        var bodyKey = JsonSerializer.Serialize(body.Value, StacJsonContext.Default.JsonElement);
        return $"{method}\0{href}\0{bodyKey}";
    }

    /// <summary>
    /// Merges the members of <paramref name="overlay"/> onto <paramref name="baseline"/>, with overlay
    /// members overriding. Both are expected to be JSON objects; non-object inputs degrade gracefully.
    /// </summary>
    private static JsonElement MergeJsonObjects(JsonElement baseline, JsonElement? overlay)
    {
        if (overlay is not { ValueKind: JsonValueKind.Object } overlayElement)
        {
            return baseline;
        }

        if (baseline.ValueKind != JsonValueKind.Object)
        {
            return overlayElement;
        }

        var merged = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in baseline.EnumerateObject())
        {
            merged[property.Name] = property.Value;
        }

        foreach (var property in overlayElement.EnumerateObject())
        {
            merged[property.Name] = property.Value;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var entry in merged)
            {
                writer.WritePropertyName(entry.Key);
                entry.Value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return JsonSerializer.Deserialize(buffer.ToArray(), StacJsonContext.Default.JsonElement);
    }

    private static StacLink? FindNextLink(StacItemCollection page)
        => page.Links?.FirstOrDefault(static link =>
            string.Equals(link.Rel, "next", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(link.Href));

    private static string BuildQueryString(StacItemsQuery? query)
    {
        if (query is null)
        {
            return string.Empty;
        }

        var parameters = CreateCommonParameters(query.Limit, query.Offset, query.Next, query.Bbox, query.Datetime);
        AddList(parameters, "ids", query.Ids);
        AddValue(parameters, "filter", query.Filter);
        AddValue(parameters, "filter-lang", query.FilterLang);
        AddValue(parameters, "sortby", query.SortBy);
        AddValue(parameters, "fields", FormatFields(query.Fields));
        AddAdditionalParameters(parameters, query.AdditionalParameters);
        return FormatQueryString(parameters);
    }

    private static string BuildQueryString(StacSearchQuery? query)
    {
        if (query is null)
        {
            return string.Empty;
        }

        var parameters = CreateCommonParameters(query.Limit, query.Offset, query.Next, query.Bbox, query.Datetime);
        AddList(parameters, "ids", query.Ids);
        AddList(parameters, "collections", query.Collections);

        // `intersects` is deliberately NOT emitted here: STAC API allows it only on POST /search,
        // and a conformant server may silently ignore it on a GET. The public GET search entry
        // points (SearchAsync/SearchJsonAsync/SearchRawAsync) detect Intersects and route to the
        // POST path, so the GET query string must never carry it.
        AddValue(parameters, "query", FormatJsonElement(query.Query));
        AddValue(parameters, "filter", query.Filter);
        AddValue(parameters, "filter-lang", query.FilterLang);
        AddValue(parameters, "sortby", query.SortBy);
        AddValue(parameters, "fields", FormatFields(query.Fields));
        AddAdditionalParameters(parameters, query.AdditionalParameters);
        return FormatQueryString(parameters);
    }

    private static List<(string Key, string? Value)> CreateCommonParameters(
        int? limit,
        int? offset,
        string? next,
        IReadOnlyList<double>? bbox,
        string? datetime)
    {
        var parameters = new List<(string Key, string? Value)>();

        if (limit.HasValue)
            parameters.Add(("limit", limit.Value.ToString(CultureInfo.InvariantCulture)));

        if (offset.HasValue)
            parameters.Add(("offset", offset.Value.ToString(CultureInfo.InvariantCulture)));

        AddValue(parameters, "next", next);

        if (bbox is { Count: >= 4 })
            parameters.Add(("bbox", string.Join(",", bbox.Select(static d => d.ToString(CultureInfo.InvariantCulture)))));

        AddValue(parameters, "datetime", datetime);
        return parameters;
    }

    private static void AddList(
        List<(string Key, string? Value)> parameters,
        string key,
        IReadOnlyList<string>? values)
    {
        if (values is { Count: > 0 })
        {
            parameters.Add((key, string.Join(",", values)));
        }
    }

    private static void AddValue(List<(string Key, string? Value)> parameters, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parameters.Add((key, value));
        }
    }

    private static void AddAdditionalParameters(
        List<(string Key, string? Value)> parameters,
        IReadOnlyDictionary<string, string?>? additionalParameters)
    {
        if (additionalParameters is not { Count: > 0 })
        {
            return;
        }

        foreach (var (key, value) in additionalParameters)
        {
            if (!string.IsNullOrWhiteSpace(key) &&
                !parameters.Any(parameter => string.Equals(parameter.Key, key, StringComparison.OrdinalIgnoreCase)))
            {
                parameters.Add((key, value));
            }
        }
    }

    private static string FormatQueryString(IReadOnlyList<(string Key, string? Value)> parameters)
    {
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

    private static string? FormatJsonElement(JsonElement? value)
    {
        if (!value.HasValue || value.Value.ValueKind is JsonValueKind.Undefined)
        {
            return null;
        }

        return value.Value.GetRawText();
    }

    private static string? FormatFields(StacFields? fields)
    {
        if (fields is null)
        {
            return null;
        }

        var parts = new List<string>();
        if (fields.Include is { Count: > 0 })
        {
            parts.AddRange(fields.Include.Where(static value => !string.IsNullOrWhiteSpace(value)));
        }

        if (fields.Exclude is { Count: > 0 })
        {
            parts.AddRange(fields.Exclude
                .Where(static value => !string.IsNullOrWhiteSpace(value))
                .Select(static value => $"-{value}"));
        }

        return parts.Count > 0 ? string.Join(",", parts) : null;
    }
}
