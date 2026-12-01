// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Coverages.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages.Terrain;

/// <summary>Typed HTTP client for Honua Terrain-RGB and Cesium Quantized-Mesh endpoints.</summary>
public sealed class HonuaTerrainClient : IHonuaTerrainClient
{
    private const long MaxMetadataBytes = 8L * 1024 * 1024;
    private const string QuantizedMeshMediaType = "application/vnd.quantized-mesh";
    private const string QuantizedMeshNormalsAccept = "application/vnd.quantized-mesh; extensions=octvertexnormals";

    private readonly HttpClient _http;
    private readonly long _maxTileBytes;

    /// <summary>Initializes a new instance of <see cref="HonuaTerrainClient"/> using DI options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaTerrainClient(HttpClient httpClient, IOptions<HonuaTerrainClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaTerrainClient"/> with explicit options.</summary>
    public HonuaTerrainClient(HttpClient httpClient, HonuaTerrainClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        var maxBytes = options?.MaxTileBytes ?? HonuaTerrainClientOptions.DefaultMaxTileBytes;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0L);
        _maxTileBytes = maxBytes;
    }

    /// <summary>Gets Terrain-RGB TileJSON metadata (<c>GET /terrain/{datasetId}/tile.json</c>).</summary>
    public async Task<TerrainMetadataResponse> GetTerrainRgbMetadataAsync(
        string datasetId,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(datasetId, nameof(datasetId));
        var body = await GetStringAsync($"/terrain/{escaped}/tile.json", cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, TerrainJsonContext.Default.TerrainMetadataResponse, "Terrain-RGB metadata");
    }

    /// <summary>Gets a Terrain-RGB PNG elevation tile (<c>GET /terrain/{datasetId}/{z}/{x}/{y}.png</c>).</summary>
    public Task<TerrainTileResponse> GetTerrainRgbTileAsync(
        string datasetId,
        TerrainTileRequest tile,
        CancellationToken cancellationToken = default)
    {
        ValidateTileCoords(tile);
        var escaped = HonuaPathSegment.Escape(datasetId, nameof(datasetId));
        var path = FormattableString.Invariant($"/terrain/{escaped}/{tile.Z}/{tile.X}/{tile.Y}.png");
        return GetTileAsync(path, acceptHeader: null, cancellationToken);
    }

    /// <summary>Gets Cesium Quantized-Mesh <c>layer.json</c> metadata (<c>GET /terrain/{datasetId}/layer.json</c>).</summary>
    public async Task<QuantizedMeshLayerMetadataResponse> GetQuantizedMeshMetadataAsync(
        string datasetId,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(datasetId, nameof(datasetId));
        var body = await GetStringAsync($"/terrain/{escaped}/layer.json", cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, TerrainJsonContext.Default.QuantizedMeshLayerMetadataResponse, "Quantized-Mesh metadata");
    }

    /// <summary>Gets a Cesium Quantized-Mesh binary elevation tile (<c>GET /terrain/{datasetId}/{z}/{x}/{y}.terrain</c>).</summary>
    public Task<TerrainTileResponse> GetQuantizedMeshTileAsync(
        string datasetId,
        QuantizedMeshTileRequest tile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tile);
        ValidateTileCoords(new TerrainTileRequest(tile.Z, tile.X, tile.Y));

        var escaped = HonuaPathSegment.Escape(datasetId, nameof(datasetId));
        var query = tile.IncludeOctVertexNormals ? "?extensions=octvertexnormals" : string.Empty;
        var accept = tile.IncludeOctVertexNormals ? QuantizedMeshNormalsAccept : QuantizedMeshMediaType;
        var path = FormattableString.Invariant($"/terrain/{escaped}/{tile.Z}/{tile.X}/{tile.Y}.terrain{query}");
        return GetTileAsync(path, accept, cancellationToken);
    }

    /// <summary>Fetches a Quantized-Mesh tile and parses its 88-byte elevation header.</summary>
    public async Task<QuantizedMeshHeader> GetQuantizedMeshHeaderAsync(
        string datasetId,
        QuantizedMeshTileRequest tile,
        CancellationToken cancellationToken = default)
    {
        var response = await GetQuantizedMeshTileAsync(datasetId, tile, cancellationToken).ConfigureAwait(false);
        return TerrainElevationDecoder.ReadQuantizedMeshHeader(response.Bytes.Span);
    }

    private async Task<string> GetStringAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, CreateRequestUri(path));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var read = await BoundedHttpContentReader.TryReadStringAsync(response.Content, MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaCoveragesException(
                response.StatusCode,
                $"Terrain metadata response exceeded the {MaxMetadataBytes} byte limit.");
        }

        var body = read.Text ?? string.Empty;
        EnsureSuccess(response, body);
        return body;
    }

    private async Task<TerrainTileResponse> GetTileAsync(
        string path,
        string? acceptHeader,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, CreateRequestUri(path));
        if (!string.IsNullOrWhiteSpace(acceptHeader))
        {
            request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse(acceptHeader));
        }

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var errRead = await BoundedHttpContentReader.TryReadStringAsync(response.Content, MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, errRead.Text ?? string.Empty);
        }

        var read = await BoundedHttpContentReader.TryReadBytesAsync(response.Content, _maxTileBytes, cancellationToken).ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaCoveragesException(
                response.StatusCode,
                $"Terrain tile response exceeded the {_maxTileBytes} byte limit.");
        }

        using var buffer = read.Buffer!;
        return new TerrainTileResponse
        {
            Bytes = buffer.ToArray(),
            ContentType = response.Content.Headers.ContentType?.ToString(),
            ContentEncoding = response.Content.Headers.ContentEncoding.FirstOrDefault(),
            ETag = response.Headers.ETag?.ToString(),
        };
    }

    private Uri CreateRequestUri(string path)
    {
        var uri = new Uri(path, UriKind.RelativeOrAbsolute);
        if (uri.IsAbsoluteUri || _http.BaseAddress is null)
        {
            return uri;
        }

        return new Uri(_http.BaseAddress.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/" + path.TrimStart('/'), UriKind.Absolute);
    }

    private static void ValidateTileCoords(TerrainTileRequest tile)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tile.Z, nameof(tile));
        ArgumentOutOfRangeException.ThrowIfNegative(tile.X, nameof(tile));
        ArgumentOutOfRangeException.ThrowIfNegative(tile.Y, nameof(tile));
    }

    private static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var fallback = string.IsNullOrWhiteSpace(response.ReasonPhrase)
            ? $"Terrain request failed with HTTP {(int)response.StatusCode}."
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

    private static T DeserializeOrThrow<T>(string body, JsonTypeInfo<T> typeInfo, string label)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize(body, typeInfo);
            if (parsed is not null)
            {
                return parsed;
            }
        }
        catch (JsonException ex)
        {
            throw new HonuaCoveragesException(
                HttpStatusCode.InternalServerError,
                $"Terrain endpoint returned invalid JSON for {label}.",
                new HonuaCoveragesErrorDetails { ResponseBody = body, InnerException = ex });
        }

        throw new HonuaCoveragesException(
            HttpStatusCode.InternalServerError,
            $"Terrain endpoint returned an empty JSON payload for {label}.",
            new HonuaCoveragesErrorDetails { ResponseBody = body });
    }
}
