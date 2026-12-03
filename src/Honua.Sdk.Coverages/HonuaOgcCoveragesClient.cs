// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Internal;
using Honua.Sdk.Coverages.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages;

/// <summary>HTTP client for the Honua OGC API - Coverages surface and <see cref="IHonuaRasterDataClient"/>.</summary>
public sealed partial class HonuaOgcCoveragesClient : IHonuaOgcCoveragesClient, IHonuaRasterDataClient
{
    private const string UnsupportedStatisticsReason =
        "OGC API Coverages does not expose a server-side raster coverage statistics endpoint.";

    private static readonly RasterDataCapabilities CapabilitiesValue = new()
    {
        SupportsMetadata = true,
        SupportsBandMetadata = true,
        SupportsCoverageStatistics = false,
        SupportsHistograms = false,
        SupportsMosaicRules = false,
        SupportsTimeSlices = true,
        SupportsNoDataMasks = true,
        SupportsWindowReads = true,
        NativeSurface = "OGC API Coverages",
    };

    private readonly HttpClient _http;
    private readonly HonuaCoveragesClientOptions _options;

    /// <summary>Initializes a new instance of <see cref="HonuaOgcCoveragesClient"/> using DI options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaOgcCoveragesClient(HttpClient httpClient, IOptions<HonuaCoveragesClientOptions> options)
        : this(httpClient, GetOptionsValue(options))
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaOgcCoveragesClient"/> with explicit options.</summary>
    public HonuaOgcCoveragesClient(HttpClient httpClient, HonuaCoveragesClientOptions options)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <summary>Stable provider name for diagnostics and adapter selection.</summary>
    public string ProviderName => "honua.ogc.coverages";

    /// <summary>Provider capabilities for raster data operations.</summary>
    public RasterDataCapabilities RasterCapabilities => CapabilitiesValue;

    /// <summary>Gets the OGC API Coverages landing page.</summary>
    public async Task<OgcCoveragesLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath()}?f=json", cancellationToken).ConfigureAwait(false);
        return Deserialize(body, CoveragesJsonContext.Default.OgcCoveragesLandingPage, "landing page");
    }

    /// <summary>Gets the OGC API Coverages conformance declaration.</summary>
    public async Task<OgcCoveragesConformance> GetConformanceAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath()}/conformance?f=json", cancellationToken).ConfigureAwait(false);
        return Deserialize(body, CoveragesJsonContext.Default.OgcCoveragesConformance, "conformance declaration");
    }

    /// <summary>Lists accessible raster coverage collections.</summary>
    public async Task<IReadOnlyList<OgcCoverageCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath()}/collections?f=json", cancellationToken).ConfigureAwait(false);
        var response = Deserialize(body, CoveragesJsonContext.Default.OgcCoverageCollectionsResponse, "coverage collections");
        return response.Collections ?? [];
    }

    /// <summary>Gets metadata for a single coverage collection.</summary>
    public async Task<OgcCoverageCollection> GetCollectionAsync(
        string collectionId,
        CancellationToken cancellationToken = default)
    {
        var escaped = EscapeCollectionId(collectionId);
        var body = await GetStringAsync($"{BasePath()}/collections/{escaped}?f=json", cancellationToken).ConfigureAwait(false);
        return Deserialize(body, CoveragesJsonContext.Default.OgcCoverageCollection, "coverage collection");
    }

    /// <summary>Gets the field-selection JSON Schema for a coverage collection.</summary>
    public async Task<OgcCoverageSchema> GetSchemaAsync(
        string collectionId,
        CancellationToken cancellationToken = default)
    {
        var escaped = EscapeCollectionId(collectionId);
        var body = await GetStringAsync($"{BasePath()}/collections/{escaped}/schema?f=json", cancellationToken).ConfigureAwait(false);
        return Deserialize(body, CoveragesJsonContext.Default.OgcCoverageSchema, "coverage schema");
    }

    /// <summary>Retrieves streaming raster coverage data with optional subsetting, scaling, and format parameters.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "HTTP response lifetime is transferred to the ResponseOwningStream owned by the returned OgcCoverageResponse.")]
    public async Task<OgcCoverageResponse> GetCoverageAsync(
        string collectionId,
        OgcCoverageRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var escaped = EscapeCollectionId(collectionId);
        var url = $"{BasePath()}/collections/{escaped}/coverage{OgcCoverageQueryBuilder.Build(request)}";

        var response = await _http.GetAsync(
            CreateRequestUri(url),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            using (response)
            {
                var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
                ThrowForFailure(response, body);
            }
        }

        try
        {
            var rawStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var ownedStream = new ResponseOwningStream(rawStream, response);
            var metadata = new OgcCoverageMetadata
            {
                ContentType = response.Content.Headers.ContentType?.MediaType,
                ContentLength = response.Content.Headers.ContentLength,
                ContentBbox = CoverageQueryHelpers.TryParseBboxHeader(
                    CoverageQueryHelpers.GetFirstHeaderValue(response, "Content-Bbox")),
                ContentCrs = CoverageQueryHelpers.GetFirstHeaderValue(response, "Content-Crs"),
                LinkHeader = CoverageQueryHelpers.GetFirstHeaderValue(response, "Link"),
            };

            return new OgcCoverageResponse(ownedStream, metadata);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private string BasePath()
    {
        var configured = string.IsNullOrWhiteSpace(_options.CoveragesApiPath)
            ? "/ogc/coverages"
            : _options.CoveragesApiPath.Trim();
        var withLeadingSlash = configured.AsSpan().StartsWith("/", StringComparison.Ordinal) ? configured : "/" + configured;
        return withLeadingSlash.TrimEnd('/');
    }

    private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            ThrowForFailure(response, body);
        }

        return body;
    }

    private static T Deserialize<T>(
        string body,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        string resourceName)
    {
        try
        {
            return JsonSerializer.Deserialize(body, typeInfo)
                ?? throw new HonuaCoveragesException(
                    HttpStatusCode.OK,
                    $"Failed to deserialize OGC API Coverages {resourceName}.",
                    new HonuaCoveragesErrorDetails { ResponseBody = body });
        }
        catch (JsonException ex)
        {
            throw new HonuaCoveragesException(
                HttpStatusCode.OK,
                $"OGC API Coverages {resourceName} response contained invalid JSON.",
                new HonuaCoveragesErrorDetails { ResponseBody = body, InnerException = ex });
        }
    }

    private static void ThrowForFailure(HttpResponseMessage response, string body)
    {
        if (CoverageErrorHelper.IsBudgetExceeded(response.StatusCode, body))
        {
            throw CoverageErrorHelper.CreateBudgetException(response, body);
        }

        var fallback = string.IsNullOrWhiteSpace(response.ReasonPhrase)
            ? $"OGC API Coverages request failed with status {(int)response.StatusCode}."
            : response.ReasonPhrase;
        var message = HonuaProblemDetailsParser.ResolveMessage(body, fallback, out var problem);
        throw new HonuaCoveragesException(
            response.StatusCode,
            message,
            new HonuaCoveragesErrorDetails
            {
                ResponseBody = body,
                ProblemType = problem?.Type,
                ProblemTitle = problem?.Title,
                ProblemDetail = problem?.Detail,
                FailureReceipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body),
            });
    }

    private static string EscapeCollectionId(string collectionId)
    {
        if (string.IsNullOrWhiteSpace(collectionId))
        {
            throw new ArgumentException("Collection id is required.", nameof(collectionId));
        }

        return HonuaPathSegment.Escape(collectionId.Trim(), nameof(collectionId));
    }

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);

    private static HonuaCoveragesClientOptions GetOptionsValue(IOptions<HonuaCoveragesClientOptions> options)
        => options?.Value ?? throw new ArgumentNullException(nameof(options));
}
