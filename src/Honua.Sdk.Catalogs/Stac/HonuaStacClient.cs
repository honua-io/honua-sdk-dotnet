// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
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

    private readonly HonuaRestTransport _rest;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaStacClient"/> class.
    /// </summary>
    public HonuaStacClient(HttpClient httpClient)
    {
        _rest = new HonuaRestTransport(
            httpClient, static (response, body) => HttpProblemResponse.EnsureAnswer(response, body, "STAC request failed"));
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
        var collections = new List<StacCollection>();
        var pages = LinkPager.ReadPagesAsync<List<StacCollection>, Uri>(
            new Uri($"{BasePath}/collections", UriKind.Relative), ReadCollectionsPageAsync, maxPages: null, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            collections.AddRange(page);
        }

        return collections.AsReadOnly();
    }

    private async Task<LinkedPage<List<StacCollection>, Uri>> ReadCollectionsPageAsync(Uri request, CancellationToken cancellationToken)
    {
        var (body, address) = await _rest.GetDocumentAsync(request, cancellationToken).ConfigureAwait(false);
        var page = HonuaResponseReader.Default.Read(body, StacJsonContext.Default.StacCollectionsResponse, "STAC collections");
        var collections = page.Collections ?? throw HonuaResponseReader.Default.Invalid("The STAC collections response lists no collections.", body);
        var next = page.Links?.FirstOrDefault(static link => string.Equals(link.Rel, "next", StringComparison.OrdinalIgnoreCase))?.Href;
        return new(collections, collections.Count, string.IsNullOrWhiteSpace(next) ? null : () => _rest.FollowLink(address, next))
        {
            MayBeEmpty = true,
            ServedBy = address,
        };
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
        if (query?.Ids is { Count: 0 })
        {
            return NoItems();
        }

        return (await ReadPageAsync(ItemsPage(collectionId, query), cancellationToken).ConfigureAwait(false)).Items;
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
        if (query?.Ids is { Count: 0 })
        {
            return NoItems();
        }

        return (await ReadPageAsync(SearchPage(query), cancellationToken).ConfigureAwait(false)).Items;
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
        if (request?.Ids is { Count: 0 })
        {
            return NoItems();
        }

        return (await ReadPageAsync(SearchPage(request), cancellationToken).ConfigureAwait(false)).Items;
    }

    /// <inheritdoc />
    public IAsyncEnumerable<StacItemCollection> GetItemsPagesAsync(
        string collectionId,
        StacItemsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        return query?.Ids is { Count: 0 }
            ? new[] { NoItems() }.ToAsyncEnumerable()
            : ReadPagesAsync(ItemsPage(collectionId, query), new StacSearchRequest(), query?.Offset, cancellationToken);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<StacItemCollection> SearchPagesAsync(
        StacSearchQuery? query = null,
        CancellationToken cancellationToken = default)
        => query?.Ids is { Count: 0 }
            ? new[] { NoItems() }.ToAsyncEnumerable()
            : ReadPagesAsync(SearchPage(query), query is null ? new StacSearchRequest() : ToSearchRequest(query), query?.Offset, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<StacItemCollection> PostSearchPagesAsync(
        StacSearchRequest? request,
        CancellationToken cancellationToken = default)
        => request?.Ids is { Count: 0 }
            ? new[] { NoItems() }.ToAsyncEnumerable()
            : ReadPagesAsync(SearchPage(request), request ?? new StacSearchRequest(), request?.Offset, cancellationToken);

    private static StacItemCollection NoItems() => new() { Features = [], NumberMatched = 0, NumberReturned = 0 };

    private async IAsyncEnumerable<StacItemCollection> ReadPagesAsync(
        StacPageRequest firstPage,
        StacSearchRequest search,
        int? offset,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var searchBody = JsonSerializer.SerializeToElement(search, StacJsonContext.Default.StacSearchRequest);
        var pages = LinkPager.ReadPagesAsync<StacItemCollection, StacPageRequest>(
            firstPage, ReadLinkedPageAsync, maxPages: null, cancellationToken);
        var isFirst = true;
        await foreach (var page in pages.ConfigureAwait(false))
        {
            if (isFirst || page.Features is { Count: > 0 })
            {
                yield return page;
            }

            isFirst = false;
        }

        async Task<LinkedPage<StacItemCollection, StacPageRequest>> ReadLinkedPageAsync(StacPageRequest request, CancellationToken token)
        {
            var (page, address) = await ReadPageAsync(request, token).ConfigureAwait(false);
            var nextLink = FindNextLink(page);
            return new(page, page.Features?.Count ?? 0, nextLink is null ? null : () => NextPage(address, nextLink, searchBody))
            {
                MayBeEmpty = true,
                ExpectedRows = page.NumberMatched - (offset ?? 0),
                ServedBy = request.At(address),
            };
        }
    }

    private StacPageRequest NextPage(Uri page, StacLink nextLink, JsonElement searchBody)
    {
        var isPost = string.Equals(nextLink.Method, "POST", StringComparison.OrdinalIgnoreCase);
        return new StacPageRequest(
            _rest.FollowLink(page, nextLink.Href),
            isPost ? ResolvePostNextLinkBody(nextLink, searchBody) : null,
            nextLink.Headers);
    }

    /// <inheritdoc />
    public async Task<JsonDocument> GetItemsJsonAsync(
        string collectionId,
        StacItemsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        return await ReadJsonAsync(ItemsPage(collectionId, query), cancellationToken).ConfigureAwait(false);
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
        return await ReadJsonAsync(SearchPage(query), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<JsonDocument> PostSearchJsonAsync(
        StacSearchRequest? request,
        CancellationToken cancellationToken = default)
    {
        return await ReadJsonAsync(SearchPage(request), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HttpResponseMessage> GetItemsRawAsync(
        string collectionId,
        StacItemsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        return await SendAsync(ItemsPage(collectionId, query), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HttpResponseMessage> SearchRawAsync(
        StacSearchQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        return await SendAsync(SearchPage(query), cancellationToken).ConfigureAwait(false);
    }

    private async Task<StacPage> ReadPageAsync(StacPageRequest page, CancellationToken cancellationToken)
    {
        var document = await ReadDocumentAsync(page, cancellationToken).ConfigureAwait(false);
        var items = HonuaResponseReader.Default.Read(document.Body, StacJsonContext.Default.StacItemCollection, "STAC items response");
        return items.Features is null
            ? throw HonuaResponseReader.Default.Invalid("The STAC items response has no features.", document.Body)
            : new StacPage(items, document.Address);
    }

    private async Task<JsonDocument> ReadJsonAsync(StacPageRequest page, CancellationToken cancellationToken)
    {
        var document = await ReadDocumentAsync(page, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.ReadDocument(document.Body, "STAC response");
    }

    private async Task<RestDocument> ReadDocumentAsync(StacPageRequest page, CancellationToken cancellationToken)
    {
        using var request = page.CreateMessage();
        return await _rest.SendForDocumentAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(StacPageRequest page, CancellationToken cancellationToken)
    {
        using var request = page.CreateMessage();
        return await _rest.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static StacPageRequest ItemsPage(string collectionId, StacItemsQuery? query) => new(new Uri(
        $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/items{BuildQueryString(query)}",
        UriKind.Relative));

    private static StacPageRequest SearchPage(StacSearchQuery? query) => query is not null && NeedsPost(query)
        ? SearchPage(ToSearchRequest(query))
        : new StacPageRequest(new Uri($"{BasePath}/search{BuildQueryString(query)}", UriKind.Relative));

    // A GET search may ignore the intersects filter and return every item, and it splits an ID at its commas.
    private static bool NeedsPost(StacSearchQuery query) => query.Intersects is not null || query.Ids?.Any(OgcIdList.HoldsSeparator) == true;

    private static StacPageRequest SearchPage(StacSearchRequest? search) => new(
        new Uri($"{BasePath}/search", UriKind.Relative),
        JsonSerializer.SerializeToElement(RequireValid(search ?? new StacSearchRequest()), StacJsonContext.Default.StacSearchRequest));

    private static StacSearchRequest RequireValid(StacSearchRequest search)
    {
        IdSelection.Require(search.Ids);
        if (search.Bbox is not null)
        {
            OgcBbox.EnsureValid(search.Bbox);
        }

        return search;
    }

    private sealed record StacPage(StacItemCollection Items, Uri Address);

    private static JsonElement ResolvePostNextLinkBody(StacLink nextLink, JsonElement originalBody)
        => nextLink.Merge is true ? MergeJsonObjects(originalBody, nextLink.Body) : nextLink.Body ?? originalBody;

    private static JsonElement MergeJsonObjects(JsonElement baseline, JsonElement? overlay)
    {
        if (overlay is not { } overlayElement)
        {
            return baseline;
        }

        if (overlayElement.ValueKind != JsonValueKind.Object || baseline.ValueKind != JsonValueKind.Object)
        {
            return overlayElement;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteMergedJsonObject(writer, baseline, overlayElement);
        }

        return JsonSerializer.Deserialize(buffer.ToArray(), StacJsonContext.Default.JsonElement);
    }

    private static void WriteMergedJsonObject(Utf8JsonWriter writer, JsonElement baseline, JsonElement overlay)
    {
        var patch = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in overlay.EnumerateObject())
        {
            patch[property.Name] = property.Value;
        }

        writer.WriteStartObject();
        foreach (var property in baseline.EnumerateObject())
        {
            if (!patch.Remove(property.Name, out var patchValue))
            {
                writer.WritePropertyName(property.Name);
                property.Value.WriteTo(writer);
                continue;
            }

            if (patchValue.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            writer.WritePropertyName(property.Name);
            WriteMergedJsonValue(writer, property.Value, patchValue);
        }

        foreach (var entry in patch)
        {
            if (entry.Value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            writer.WritePropertyName(entry.Key);
            WriteMergedJsonValue(writer, default, entry.Value);
        }

        writer.WriteEndObject();
    }

    private static void WriteMergedJsonValue(Utf8JsonWriter writer, JsonElement baseline, JsonElement patch)
    {
        if (patch.ValueKind == JsonValueKind.Object)
        {
            if (baseline.ValueKind == JsonValueKind.Object)
            {
                WriteMergedJsonObject(writer, baseline, patch);
                return;
            }

            writer.WriteStartObject();
            foreach (var property in patch.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.Null)
                {
                    writer.WritePropertyName(property.Name);
                    WriteMergedJsonValue(writer, default, property.Value);
                }
            }

            writer.WriteEndObject();
            return;
        }

        patch.WriteTo(writer);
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
        IdSelection.Require(query.Ids);
        AddValue(parameters, "ids", query.Ids is null ? null : OgcIdList.Format(query.Ids));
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
        IdSelection.Require(query.Ids);
        AddValue(parameters, "ids", query.Ids is null ? null : OgcIdList.Format(query.Ids));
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

        if (bbox is not null)
            parameters.Add(("bbox", OgcBbox.Format(bbox)));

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
