// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.VectorTileServer;

/// <summary>Typed HTTP client for the Honua GeoServices <c>VectorTileServer</c> REST API.</summary>
public sealed class HonuaVectorTileServerClient : IHonuaVectorTileServerClient
{
    /// <summary>Default maximum binary tile or asset payload size in bytes (16 MiB).</summary>
    public const long DefaultMaxPayloadBytes = 16L * 1024 * 1024;

    private const long MaxJsonResponseBytes = 8L * 1024 * 1024;
    private readonly HttpClient _http;
    private readonly long _maxPayloadBytes;

    /// <summary>Initializes a new instance of <see cref="HonuaVectorTileServerClient"/>.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaVectorTileServerClient(HttpClient httpClient)
        : this(httpClient, DefaultMaxPayloadBytes)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaVectorTileServerClient"/> with a custom payload byte limit.</summary>
    public HonuaVectorTileServerClient(HttpClient httpClient, long maxPayloadBytes)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxPayloadBytes, 0L);
        _maxPayloadBytes = maxPayloadBytes;
    }

    /// <summary>Gets service metadata and tiling scheme information for a VectorTileServer service.</summary>
    public async Task<VectorTileServerMetadata> GetServiceMetadataAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BuildBasePath(serviceId)}?f=json", cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, VectorTileServerJsonContext.Default.VectorTileServerMetadata, "service metadata");
    }

    /// <summary>Gets the root Mapbox GL style JSON document (<c>resources/styles/root.json</c>).</summary>
    public Task<string> GetRootStyleJsonAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
        => GetStringAsync($"{BuildBasePath(serviceId)}/resources/styles/root.json", cancellationToken);

    /// <summary>Gets a style sub-resource JSON document under <c>resources/styles/{resourcePath}</c>.</summary>
    public Task<string> GetStyleResourceAsync(
        string serviceId,
        string resourcePath,
        CancellationToken cancellationToken = default)
    {
        var escapedResource = EscapeRelativePath(resourcePath, nameof(resourcePath));
        return GetStringAsync($"{BuildBasePath(serviceId)}/resources/styles/{escapedResource}", cancellationToken);
    }

    /// <summary>Gets a sprite resource under <c>resources/sprites/{spriteResource}</c>.</summary>
    public async Task<VectorTileBinaryResource> GetSpriteResourceAsync(
        string serviceId,
        string spriteResource,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(spriteResource, nameof(spriteResource));
        var (bytes, contentType, _) = await GetBinaryAsync(
            $"{BuildBasePath(serviceId)}/resources/sprites/{escaped}",
            cancellationToken).ConfigureAwait(false);
        return new VectorTileBinaryResource { Bytes = bytes, ContentType = contentType };
    }

    /// <summary>Gets a font glyph range PBF under <c>resources/fonts/{fontstack}/{range}.pbf</c>.</summary>
    public async Task<VectorTileBinaryResource> GetFontGlyphsAsync(
        string serviceId,
        VectorTileFontRangeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var escapedStack = HonuaPathSegment.Escape(request.FontStack, nameof(request.FontStack));
        var escapedRange = HonuaPathSegment.Escape(request.Range, nameof(request.Range));
        var (bytes, contentType, _) = await GetBinaryAsync(
            $"{BuildBasePath(serviceId)}/resources/fonts/{escapedStack}/{escapedRange}.pbf",
            cancellationToken).ConfigureAwait(false);
        return new VectorTileBinaryResource { Bytes = bytes, ContentType = contentType };
    }

    /// <summary>Gets the root tile-availability map (<c>tilemap</c>).</summary>
    public async Task<VectorTileMapResponse> GetRootTileMapAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BuildBasePath(serviceId)}/tilemap", cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, VectorTileServerJsonContext.Default.VectorTileMapResponse, "root tilemap");
    }

    /// <summary>Gets the tile-availability map for a specific tile block (<c>tilemap/{z}/{y}/{x}/{width}/{height}</c>).</summary>
    public async Task<VectorTileMapResponse> GetTileMapAsync(
        string serviceId,
        VectorTileMapRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(request.Z, nameof(request));
        ArgumentOutOfRangeException.ThrowIfNegative(request.Y, nameof(request));
        ArgumentOutOfRangeException.ThrowIfNegative(request.X, nameof(request));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Width, 0, nameof(request));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Height, 0, nameof(request));

        var path = FormattableString.Invariant(
            $"{BuildBasePath(serviceId)}/tilemap/{request.Z}/{request.Y}/{request.X}/{request.Width}/{request.Height}");
        var body = await GetStringAsync(path, cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, VectorTileServerJsonContext.Default.VectorTileMapResponse, "tilemap");
    }

    /// <summary>Gets a protobuf Mapbox Vector Tile (<c>tile/{z}/{y}/{x}.pbf</c>).</summary>
    public async Task<VectorTileData> GetTileAsync(
        string serviceId,
        VectorTileCoordinates tile,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tile.Z, nameof(tile));
        ArgumentOutOfRangeException.ThrowIfNegative(tile.Y, nameof(tile));
        ArgumentOutOfRangeException.ThrowIfNegative(tile.X, nameof(tile));

        var path = FormattableString.Invariant($"{BuildBasePath(serviceId)}/tile/{tile.Z}/{tile.Y}/{tile.X}.pbf");
        var (bytes, contentType, eTag) = await GetBinaryAsync(path, cancellationToken).ConfigureAwait(false);
        return new VectorTileData { Bytes = bytes, ContentType = contentType, ETag = eTag };
    }

    private async Task<string> GetStringAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, GeoServicesHttp.CreateRequestUri(path));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken).ConfigureAwait(false);
        GeoServicesHttp.EnsureSuccess(response, body);
        return body;
    }

    private async Task<(byte[] Bytes, string? ContentType, string? ETag)> GetBinaryAsync(
        string path,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, GeoServicesHttp.CreateRequestUri(path));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        var eTag = response.Headers.ETag?.ToString();
        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (response.StatusCode == HttpStatusCode.NoContent)
        {
            return ([], contentType, eTag);
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await GeoServicesHttp.ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, errorBody);
        }

        var read = await BoundedHttpContentReader.TryReadBytesAsync(response.Content, _maxPayloadBytes, cancellationToken).ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaFeatureServerResponseTooLargeException(
                response.StatusCode,
                GeoServicesHttp.RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
                _maxPayloadBytes,
                read.DeclaredContentLength);
        }

        using var buffer = read.Buffer!;
        return (buffer.ToArray(), contentType, eTag);
    }

    private static string BuildBasePath(string serviceId)
    {
        if (string.IsNullOrWhiteSpace(serviceId))
        {
            throw new ArgumentException("Service identifier is required.", nameof(serviceId));
        }

        var segments = serviceId.Trim().Trim('/').Split('/');
        if (!HonuaFeatureServerClient.AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException(
                "A service id must be one or more non-empty folder/name segments without '.' or '..'.",
                nameof(serviceId));
        }

        var escaped = string.Join('/', segments.Select(Uri.EscapeDataString));
        return $"/rest/services/{escaped}/VectorTileServer";
    }

    private static string EscapeRelativePath(string relativePath, string paramName)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException("Resource path is required.", paramName);
        }

        var segments = relativePath.Trim().Trim('/').Split('/');
        if (!HonuaFeatureServerClient.AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException("Resource path must not contain empty or dot segments.", paramName);
        }

        return string.Join('/', segments.Select(Uri.EscapeDataString));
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
            throw new HonuaFeatureServerException(
                HttpStatusCode.InternalServerError,
                $"VectorTileServer returned invalid JSON for {label}.",
                body,
                ex);
        }

        throw new HonuaFeatureServerException(
            HttpStatusCode.InternalServerError,
            $"VectorTileServer returned an empty JSON payload for {label}.",
            body);
    }
}
