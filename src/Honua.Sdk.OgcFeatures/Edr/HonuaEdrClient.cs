// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Edr.Models;
using Honua.Sdk.OgcFeatures.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Edr;

/// <summary>AOT-safe HTTP client for OGC API - Environmental Data Retrieval (EDR) endpoints.</summary>
public sealed class HonuaEdrClient : IHonuaEdrClient
{
    private const string CoverageJsonMediaType = "application/prs.coveragejson+json";
    private readonly HttpClient _http;
    private readonly HonuaEdrClientOptions _options;
    private readonly string _basePath;

    /// <summary>Initializes a new <see cref="HonuaEdrClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaEdrClient(HttpClient httpClient, IOptions<HonuaEdrClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaEdrClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaEdrClient(HttpClient httpClient, HonuaEdrClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaEdrClientOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_options.MaxResponseBytes, nameof(options));
        _basePath = OgcClassicClientHelpers.NormalizeBasePath(_options.BasePath);
    }

    private readonly record struct JsonEndpoint<T>(string Path, JsonTypeInfo<T> TypeInfo, string Label);

    /// <summary>Retrieves the OGC API - EDR landing page.</summary>
    public Task<EdrLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonEndpoint<EdrLandingPage>(
                _basePath.Length == 0 ? "/" : _basePath,
                EdrJsonContext.Default.EdrLandingPage,
                "landing page"),
            cancellationToken);

    /// <summary>Retrieves the OGC API - EDR conformance declaration.</summary>
    public Task<EdrConformance> GetConformanceAsync(CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonEndpoint<EdrConformance>(
                $"{_basePath}/conformance",
                EdrJsonContext.Default.EdrConformance,
                "conformance"),
            cancellationToken);

    /// <summary>Lists all OGC API - EDR collections.</summary>
    public Task<EdrCollections> GetCollectionsAsync(CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonEndpoint<EdrCollections>(
                $"{_basePath}/collections",
                EdrJsonContext.Default.EdrCollections,
                "collections"),
            cancellationToken);

    /// <summary>Retrieves metadata for a single OGC API - EDR collection.</summary>
    public Task<EdrCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        var segment = EncodeCollectionId(collectionId);
        return GetJsonAsync(
            new JsonEndpoint<EdrCollection>(
                $"{_basePath}/collections/{segment}",
                EdrJsonContext.Default.EdrCollection,
                "collection"),
            cancellationToken);
    }

    /// <summary>Runs a point time-series position query returning CoverageJSON, or <c>null</c> on HTTP 204.</summary>
    public Task<EdrCoverageResponse?> QueryPositionAsync(
        string collectionId,
        EdrPositionRequest request,
        CancellationToken cancellationToken = default)
    {
        var segment = EncodeCollectionId(collectionId);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Coords);

        var query = new List<string>();
        OgcClassicClientHelpers.AddQueryParamIfValue(query, "coords", request.Coords.Trim());
        AppendCommonQuery(query, request.DateTime, request.ParameterNames, request.Format);
        OgcClassicClientHelpers.AddQueryParamIfValue(query, "crs", request.Crs);
        return GetCoverageAsync($"{_basePath}/collections/{segment}/position?{string.Join('&', query)}", cancellationToken);
    }

    /// <summary>Runs an area/subset cube query returning CoverageJSON, or <c>null</c> on HTTP 204.</summary>
    public Task<EdrCoverageResponse?> QueryCubeAsync(
        string collectionId,
        EdrCubeRequest request,
        CancellationToken cancellationToken = default)
    {
        var segment = EncodeCollectionId(collectionId);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Bbox);
        if (request.ResolutionX is { } resolutionX)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(resolutionX, nameof(request));
        }

        var query = new List<string>();
        OgcClassicClientHelpers.AddQueryParamIfValue(query, "bbox", request.Bbox.Trim());
        AppendCommonQuery(query, request.DateTime, request.ParameterNames, request.Format);
        if (request.ResolutionX is { } rx)
        {
            query.Add($"resolution-x={rx.ToString(CultureInfo.InvariantCulture)}");
        }

        OgcClassicClientHelpers.AddQueryParamIfValue(query, "crs", request.Crs);
        return GetCoverageAsync($"{_basePath}/collections/{segment}/cube?{string.Join('&', query)}", cancellationToken);
    }

    private async Task<T> GetJsonAsync<T>(JsonEndpoint<T> endpoint, CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(endpoint.Path, UriKind.Relative));
        httpRequest.Headers.Accept.ParseAdd("application/json");
        using var response = await _http.SendOrFailAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var body = await ReadTextAsync(response, cancellationToken).ConfigureAwait(false);
        HttpProblemResponse.EnsureSuccess(response, body, "OGC API - EDR request failed");
        return HonuaResponseReader.Default.Read(body, endpoint.TypeInfo, $"OGC API - EDR {endpoint.Label} response");
    }

    private async Task<EdrCoverageResponse?> GetCoverageAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(relativeUrl, UriKind.Relative));
        httpRequest.Headers.Accept.ParseAdd(CoverageJsonMediaType);
        using var response = await _http.SendOrFailAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return null;
        }

        var body = await ReadTextAsync(response, cancellationToken).ConfigureAwait(false);
        HttpProblemResponse.EnsureSuccess(response, body, "OGC API - EDR coverage query failed");
        using var doc = HonuaResponseReader.Default.ReadDocument(body, "OGC API - EDR coverage");
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw HonuaResponseReader.Default.Invalid("Expected a JSON object for the OGC API - EDR coverage response.", body);
        }

        var root = doc.RootElement.Clone();
        var type = root.TryGetProperty("type", out var typeProp) && typeProp.ValueKind == JsonValueKind.String
            ? typeProp.GetString() ?? string.Empty
            : string.Empty;
        return new EdrCoverageResponse { Type = type, Raw = root };
    }

    private async Task<string> ReadTextAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, _options.MaxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaHttpException(
                $"OGC API - EDR response exceeded maximum allowed size of {_options.MaxResponseBytes} bytes.",
                HonuaHttpFailure.ResponseTooLarge(response));
        }

        return read.Text ?? string.Empty;
    }

    private static void AppendCommonQuery(
        List<string> query,
        string? dateTime,
        IReadOnlyList<string>? parameterNames,
        string? format)
    {
        OgcClassicClientHelpers.AddQueryParamIfValue(query, "datetime", dateTime);
        if (parameterNames is { Count: > 0 })
        {
            var joined = string.Join(',', parameterNames.Where(static p => !string.IsNullOrWhiteSpace(p)).Select(static p => p.Trim()));
            OgcClassicClientHelpers.AddQueryParamIfValue(query, "parameter-name", joined);
        }

        OgcClassicClientHelpers.AddQueryParamIfValue(query, "f", format);
    }

    private static string EncodeCollectionId(string collectionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        var trimmed = collectionId.Trim();
        if (trimmed is "." or ".." || trimmed.Contains('/', StringComparison.Ordinal) || trimmed.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Invalid EDR collection id '{collectionId}'.", nameof(collectionId));
        }

        return Uri.EscapeDataString(trimmed);
    }
}
