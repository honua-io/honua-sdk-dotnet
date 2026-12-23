// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.OData.Internal;
using Honua.Sdk.OgcFeatures.OData.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.OData;

/// <summary>AOT-safe OData v4 HTTP client supporting queries, delta tracking, and entity CRUD.</summary>
public sealed class HonuaODataClient : IHonuaODataClient
{
    private const string ODataVersionHeader = "OData-Version";
    private const string ODataVersionValue = "4.0";
    private const string TrackChangesPreferValue = "odata.track-changes";

    private readonly HttpClient _http;
    private readonly HonuaODataClientOptions _options;
    private readonly string _basePath;

    /// <summary>Initializes a new <see cref="HonuaODataClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaODataClient(HttpClient httpClient, IOptions<HonuaODataClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaODataClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaODataClient(HttpClient httpClient, HonuaODataClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaODataClientOptions();
        _basePath = OgcClassicClientHelpers.NormalizeBasePath(_options.BasePath);
    }

    private string ServiceRoot => OgcClassicClientHelpers.PathOf(_http.BaseAddress) + _basePath;

    /// <summary>Retrieves the OData v4 service document listing available entity sets.</summary>
    public async Task<ODataServiceDocument> GetServiceDocumentAsync(CancellationToken cancellationToken = default)
    {
        var uri = new Uri(ServiceRoot.Length == 0 ? "/" : ServiceRoot, UriKind.Relative);
        using var request = CreateJsonRequest(HttpMethod.Get, uri);
        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        return ODataResponseParser.ParseServiceDocument(body);
    }

    /// <summary>Retrieves the OData v4 CSDL EDMX metadata XML document.</summary>
    public async Task<string> GetMetadataAsync(CancellationToken cancellationToken = default)
    {
        var uri = new Uri($"{ServiceRoot}/$metadata", UriKind.Relative);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation(ODataVersionHeader, ODataVersionValue);
        request.Headers.Accept.ParseAdd("application/xml");
        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        return body;
    }

    /// <summary>Queries a single page of entities from an OData entity set.</summary>
    public async Task<ODataEntityPage> QueryEntitiesAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = ODataUriBuilder.BuildCollectionUri(ServiceRoot, entitySet, query);
        var read = query?.TrackChanges == true
            ? ReadTrackedPageAsync(uri, cancellationToken)
            : ReadPageAsync(uri, cancellationToken);
        var page = await read.ConfigureAwait(false);
        ODataGeometryCrs.EnsureRequested(page.Entities, query?.OutputCrs);
        return page;
    }

    /// <summary>Fetches the next page of entities from an <c>@odata.nextLink</c> URI.</summary>
    public Task<ODataEntityPage> QueryNextPageAsync(Uri nextLink, CancellationToken cancellationToken = default)
        => ReadPageAsync(NextPageUri(nextLink), cancellationToken);

    /// <summary>Streams the pages of a query by following same-origin <c>@odata.nextLink</c> cursors.</summary>
    public async IAsyncEnumerable<ODataEntityPage> QueryPagesAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var tracksChanges = query?.TrackChanges == true;
        var rowsLeft = tracksChanges ? null : query?.Top;
        var firstQuery = rowsLeft is >= 0 and < int.MaxValue ? query! with { Top = rowsLeft + 1 } : query;
        var firstPage = ToAbsolute(ODataUriBuilder.BuildCollectionUri(ServiceRoot, entitySet, firstQuery));
        var pages = LinkPager.ReadPagesAsync<ODataEntityPage, Uri>(firstPage, ReadLinkedPageAsync, _options.MaxAutoPages, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            if (page.Entities.Count >= rowsLeft)
            {
                yield return EndAt(page, rowsLeft.Value);
                yield break;
            }

            yield return page;
            rowsLeft -= page.Entities.Count;
        }

        async Task<LinkedPage<ODataEntityPage, Uri>> ReadLinkedPageAsync(Uri uri, CancellationToken token)
        {
            var read = tracksChanges && uri == firstPage ? ReadTrackedPageAsync(uri, token) : ReadPageAsync(uri, token);
            var page = await read.ConfigureAwait(false);
            ODataGeometryCrs.EnsureRequested(page.Entities, query?.OutputCrs);
            return new(page, page.Entities.Count, page.NextLink is { } nextLink ? () => ToAbsolute(NextPageUri(nextLink)) : null)
            {
                MayBeEmpty = true,
            };
        }
    }

    private static ODataEntityPage EndAt(ODataEntityPage page, int rowCount) => page with
    {
        Entities = page.Entities.Take(rowCount).ToArray(),
        HasMoreResults = page.HasMoreResults || page.Entities.Count > rowCount,
        NextLink = null,
    };

    private Uri ToAbsolute(Uri uri) => _http.BaseAddress is { } baseAddress ? new Uri(baseAddress, uri) : uri;

    private Uri NextPageUri(Uri nextLink) => ODataUriBuilder.ResolveContinuationUri(_http.BaseAddress, ServiceRoot, nextLink);

    private async Task<ODataEntityPage> ReadPageAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = CreateJsonRequest(HttpMethod.Get, uri);
        return await ReadPageAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ODataEntityPage> ReadTrackedPageAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = CreateJsonRequest(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("Prefer", TrackChangesPreferValue);
        return await ReadPageAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ODataEntityPage> ReadPageAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        return ODataResponseParser.ParseEntityPage(body);
    }

    /// <summary>Retrieves the raw matching entity count from <c>/$count</c>.</summary>
    public async Task<long> GetCountAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = ODataUriBuilder.BuildCountUri(ServiceRoot, entitySet, query);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation(ODataVersionHeader, ODataVersionValue);
        request.Headers.Accept.ParseAdd("text/plain");
        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        var trimmed = body.Trim();
        if (!long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
        {
            throw ODataResponseParser.Reader.Invalid($"Invalid OData $count response: '{trimmed}'.", body);
        }

        return count;
    }

    /// <summary>Retrieves a single entity by key predicate.</summary>
    public async Task<ODataEntityResult> GetEntityAsync(
        ODataEntityKey key,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = ODataUriBuilder.BuildEntityUri(ServiceRoot, key, query);
        using var request = CreateJsonRequest(HttpMethod.Get, uri);
        var result = await SendEntityRequestAsync(request, cancellationToken).ConfigureAwait(false);
        ODataGeometryCrs.EnsureRequested(result.Entity is { } entity ? [entity] : [], query?.OutputCrs);
        return result;
    }

    /// <summary>Requests a change-tracked baseline or delta feed page for an entity set.</summary>
    public async Task<ODataDeltaPage> GetDeltaAsync(
        string entitySet,
        ODataQueryOptions? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = ODataUriBuilder.BuildCollectionUri(ServiceRoot, entitySet, query);
        using var request = CreateJsonRequest(HttpMethod.Get, uri);
        if (string.IsNullOrWhiteSpace(query?.DeltaToken))
        {
            request.Headers.TryAddWithoutValidation("Prefer", TrackChangesPreferValue);
        }

        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        var page = ODataResponseParser.ParseDeltaPage(body);
        ODataGeometryCrs.EnsureRequested(page.Entities, query?.OutputCrs);
        return page;
    }

    /// <summary>Polls or continues a delta feed using a server-issued <c>@odata.deltaLink</c> or <c>@odata.nextLink</c>.</summary>
    public async Task<ODataDeltaPage> GetDeltaByLinkAsync(Uri deltaLink, CancellationToken cancellationToken = default)
    {
        var resolved = ODataUriBuilder.ResolveContinuationUri(_http.BaseAddress, ServiceRoot, deltaLink);
        using var request = CreateJsonRequest(HttpMethod.Get, resolved);
        var (_, body) = await SendAndReadStringAsync(request, cancellationToken).ConfigureAwait(false);
        return ODataResponseParser.ParseDeltaPage(body);
    }

    /// <summary>Creates a new entity in the specified entity set via HTTP POST.</summary>
    public async Task<ODataEntityResult> CreateEntityAsync(
        string entitySet,
        ODataEntityWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = ODataUriBuilder.BuildCollectionUri(ServiceRoot, entitySet, query: null);
        using var httpRequest = CreateJsonWriteRequest(HttpMethod.Post, uri, request);
        return await SendEntityRequestAsync(httpRequest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Replaces an existing entity via HTTP PUT.</summary>
    public async Task<ODataEntityResult> UpdateEntityAsync(
        ODataEntityKey key,
        ODataEntityWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = ODataUriBuilder.BuildEntityUri(ServiceRoot, key, query: null);
        using var httpRequest = CreateJsonWriteRequest(HttpMethod.Put, uri, request);
        return await SendEntityRequestAsync(httpRequest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Partially updates an existing entity via HTTP PATCH.</summary>
    public async Task<ODataEntityResult> PatchEntityAsync(
        ODataEntityKey key,
        ODataEntityWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var uri = ODataUriBuilder.BuildEntityUri(ServiceRoot, key, query: null);
        using var httpRequest = CreateJsonWriteRequest(HttpMethod.Patch, uri, request);
        return await SendEntityRequestAsync(httpRequest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deletes an existing entity via HTTP DELETE.</summary>
    public async Task DeleteEntityAsync(
        ODataEntityKey key,
        ODataWriteOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var uri = ODataUriBuilder.BuildEntityUri(ServiceRoot, key, query: null);
        using var httpRequest = CreateJsonRequest(HttpMethod.Delete, uri);
        ApplyWriteHeaders(httpRequest, options);
        _ = await SendAndReadStringAsync(httpRequest, cancellationToken).ConfigureAwait(false);
    }

    private static HttpRequestMessage CreateJsonRequest(HttpMethod method, Uri uri)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.TryAddWithoutValidation(ODataVersionHeader, ODataVersionValue);
        request.Headers.Accept.ParseAdd("application/json");
        return request;
    }

    private static HttpRequestMessage CreateJsonWriteRequest(HttpMethod method, Uri uri, ODataEntityWriteRequest writeRequest)
    {
        var httpRequest = CreateJsonRequest(method, uri);
        ApplyWriteHeaders(httpRequest, writeRequest.Options);
        var json = JsonSerializer.Serialize(writeRequest.Payload, ODataJsonContext.Default.JsonElement);
        httpRequest.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return httpRequest;
    }

    private static void ApplyWriteHeaders(HttpRequestMessage request, ODataWriteOptions? options)
    {
        if (options is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(options.IfMatch))
        {
            request.Headers.TryAddWithoutValidation("If-Match", options.IfMatch);
        }

        if (!string.IsNullOrWhiteSpace(options.IfNoneMatch))
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", options.IfNoneMatch);
        }

        if (!string.IsNullOrWhiteSpace(options.Prefer))
        {
            request.Headers.TryAddWithoutValidation("Prefer", options.Prefer);
        }
    }

    private async Task<ODataEntityResult> SendEntityRequestAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _http
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var body = await ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw ODataResponseParser.CreateErrorException(response, body);
        }

        var entity = response.StatusCode == HttpStatusCode.NoContent
            ? null
            : ODataResponseParser.ParseOptionalEntity(request, body);
        return new ODataEntityResult
        {
            StatusCode = response.StatusCode,
            ETag = response.Headers.ETag?.ToString(),
            Location = ResponseLocation.Read(response) ?? ResponseLocation.ReadHeader(response, "OData-EntityId"),
            Crs = entity is { } value ? ODataGeometryCrs.ReadShared([value]) : null,
            Entity = entity,
        };
    }

    private async Task<(HttpStatusCode StatusCode, string Body)> SendAndReadStringAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var response = await _http
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var body = await ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw ODataResponseParser.CreateErrorException(response, body);
        }

        return (response.StatusCode, body);
    }

    private async Task<string> ReadBoundedStringAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, _options.MaxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaODataException(
                $"OData response exceeded maximum allowed size of {_options.MaxResponseBytes} bytes.",
                HonuaHttpFailure.ResponseTooLarge(response));
        }

        return read.Text ?? string.Empty;
    }
}
