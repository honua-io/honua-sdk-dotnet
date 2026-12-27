// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Processes.Enrichment;

/// <summary>AOT-safe HTTP client for Honua data enrichment discovery and execution endpoints.</summary>
public sealed class HonuaEnrichmentClient : IHonuaEnrichmentClient
{
    private const long DefaultMaxResponseBytes = 32L * 1024 * 1024;
    private readonly HttpClient _http;
    private readonly long _maxResponseBytes;

    /// <summary>Initializes a new <see cref="HonuaEnrichmentClient"/> with an <see cref="HttpClient"/> and optional response byte cap.</summary>
    public HonuaEnrichmentClient(HttpClient httpClient, long maxResponseBytes = DefaultMaxResponseBytes)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResponseBytes);
        _maxResponseBytes = maxResponseBytes;
    }

    /// <summary>Lists operator-curated enrichment catalog datasets (<c>GET /api/enrich/catalog</c>).</summary>
    public Task<EnrichmentCatalogResponse> ListCatalogAsync(CancellationToken cancellationToken = default)
        => GetJsonAsync("/api/enrich/catalog", EnrichmentJsonContext.Default.EnrichmentCatalogResponse, cancellationToken);

    /// <summary>Lists managed enrichment datasets visible to the caller (<c>GET /api/enrich/datasets</c>).</summary>
    public Task<EnrichmentDatasetsResponse> ListDatasetsAsync(CancellationToken cancellationToken = default)
        => GetJsonAsync("/api/enrich/datasets", EnrichmentJsonContext.Default.EnrichmentDatasetsResponse, cancellationToken);

    /// <summary>Retrieves metadata for a single managed enrichment dataset (<c>GET /api/enrich/datasets/{id}</c>).</summary>
    public Task<EnrichmentDatasetMetadata> GetDatasetAsync(string id, CancellationToken cancellationToken = default)
    {
        var encoded = EncodeId(id);
        return GetJsonAsync($"/api/enrich/datasets/{encoded}", EnrichmentJsonContext.Default.EnrichmentDatasetMetadata, cancellationToken);
    }

    /// <summary>Enriches a source layer with attributes from a registered enrichment dataset (<c>POST /api/enrich</c>).</summary>
    public async Task<EnrichmentResult> EnrichAsync(EnrichmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.DatasetId) && string.IsNullOrWhiteSpace(request.DatasetKey))
        {
            throw new ArgumentException("Either DatasetId or DatasetKey is required.", nameof(request));
        }

        if (request.DistanceMeters is { } distance && (!double.IsFinite(distance) || distance <= 0d))
        {
            throw new ArgumentOutOfRangeException(nameof(request), distance, "DistanceMeters must be a positive finite value.");
        }

        var payload = JsonSerializer.Serialize(request, EnrichmentJsonContext.Default.EnrichmentRequest);
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/enrich", UriKind.Relative))
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        httpRequest.Headers.Accept.ParseAdd("application/geo+json");
        using var response = await _http.SendOrFailAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var body = await ReadTextAsync(response, cancellationToken).ConfigureAwait(false);
        HttpProblemResponse.EnsureSuccess(response, body, "Data enrichment request failed");
        using var doc = HonuaResponseReader.Default.ReadDocument(body, "Data enrichment response");
        return new EnrichmentResult { GeoJson = doc.RootElement.Clone() };
    }

    private async Task<T> GetJsonAsync<T>(string relativeUrl, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(relativeUrl, UriKind.Relative));
        httpRequest.Headers.Accept.ParseAdd("application/json");
        using var response = await _http.SendOrFailAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var body = await ReadTextAsync(response, cancellationToken).ConfigureAwait(false);
        HttpProblemResponse.EnsureSuccess(response, body, "Data enrichment request failed");
        return HonuaResponseReader.Default.Read(body, typeInfo, "Data enrichment response");
    }

    private async Task<string> ReadTextAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, _maxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaHttpException(
                $"Data enrichment response exceeded maximum allowed size of {_maxResponseBytes} bytes.",
                HonuaHttpFailure.ResponseTooLarge(response));
        }

        return read.Text ?? string.Empty;
    }

    private static string EncodeId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var trimmed = id.Trim();
        if (trimmed is "." or ".." || trimmed.Contains('/', StringComparison.Ordinal) || trimmed.Contains('\\', StringComparison.Ordinal))
        {
            throw new ArgumentException($"Invalid enrichment dataset id '{id}'.", nameof(id));
        }

        return Uri.EscapeDataString(trimmed);
    }
}
