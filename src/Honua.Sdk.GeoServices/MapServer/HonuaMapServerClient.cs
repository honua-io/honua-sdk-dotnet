// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.GeoServices.MapServer;

/// <summary>AOT-safe typed client for Honua GeoServices MapServer endpoints.</summary>
public sealed class HonuaMapServerClient : IHonuaMapServerClient
{
    private readonly HttpClient _http;
    private readonly long _maxImageBytes;

    /// <summary>Initializes a new <see cref="HonuaMapServerClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaMapServerClient(HttpClient httpClient, IOptions<HonuaMapServerClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaMapServerClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaMapServerClient(HttpClient httpClient, HonuaMapServerClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        var effective = options ?? new HonuaMapServerClientOptions();
        _maxImageBytes = effective.MaxImageBytes > 0
            ? effective.MaxImageBytes
            : HonuaMapServerClientOptions.DefaultMaxImageBytes;
    }

    /// <summary>Fetches MapServer service metadata (<c>GET /rest/services/{serviceId}/MapServer?f=json</c>).</summary>
    public async Task<MapServerServiceInfo> GetServiceInfoAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
    {
        var path = $"{BuildServiceBasePath(serviceId)}?f=json";
        var body = await GeoServicesHttp.GetStringAsync(_http, path, cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, MapServerJsonContext.Default.MapServerServiceInfo, "MapServer service info");
    }

    /// <summary>Renders a map image or export metadata (<c>/rest/services/{serviceId}/MapServer/export</c>).</summary>
    public async Task<MapServerExportResult> ExportMapAsync(
        string serviceId,
        MapServerExportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.BoundingBox);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Height, 0);

        var path = $"{BuildServiceBasePath(serviceId)}/export";
        var formPairs = BuildExportParameters(request);
        using var message = new HttpRequestMessage(HttpMethod.Post, GeoServicesHttp.CreateRequestUri(path))
        {
            Content = new FormUrlEncodedContent(formPairs),
        };
        using var response = await _http
            .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        if (!response.IsSuccessStatusCode || GeoServicesHttp.IsJsonMediaType(mediaType))
        {
            var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, body);
            var metadata = DeserializeOrThrow(body, MapServerJsonContext.Default.MapServerExportImageMetadata, "MapServer export");
            return new MapServerExportResult { ContentType = mediaType, Metadata = metadata };
        }

        var bytes = await ReadBoundedBytesAsync(response, cancellationToken).ConfigureAwait(false);
        return new MapServerExportResult { ImageBytes = bytes, ContentType = mediaType };
    }

    /// <summary>Identifies features intersecting a map geometry (<c>/rest/services/{serviceId}/MapServer/identify</c>).</summary>
    public async Task<MapServerIdentifyResponse> IdentifyAsync(
        string serviceId,
        MapServerIdentifyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Geometry);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.MapExtent);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ImageDisplay);

        var path = $"{BuildServiceBasePath(serviceId)}/identify";
        var parameters = new (string Key, string? Value)[]
        {
            ("f", "json"),
            ("geometry", request.Geometry),
            ("geometryType", request.GeometryType),
            ("sr", request.Crs),
            ("layers", request.Layers),
            ("layerDefs", request.LayerDefinitions),
            ("tolerance", request.Tolerance.ToString(CultureInfo.InvariantCulture)),
            ("mapExtent", request.MapExtent),
            ("imageDisplay", request.ImageDisplay),
            ("returnGeometry", request.IncludeGeometry ? "true" : "false"),
        };

        var body = await GeoServicesHttp.PostFormAsync(_http, path, parameters, cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, MapServerJsonContext.Default.MapServerIdentifyResponse, "MapServer identify");
    }

    /// <summary>Searches layer attributes for text matches (<c>/rest/services/{serviceId}/MapServer/find</c>).</summary>
    public async Task<MapServerFindResponse> FindAsync(
        string serviceId,
        MapServerFindRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SearchText);
        if (request.LayerIds is null || request.LayerIds.Count == 0)
        {
            throw new ArgumentException("At least one layer ID is required for MapServer Find.", nameof(request));
        }

        var path = $"{BuildServiceBasePath(serviceId)}/find";
        var layers = string.Join(',', request.LayerIds.Select(static id => id.ToString(CultureInfo.InvariantCulture)));
        var searchFields = request.SearchFields is { Count: > 0 } ? string.Join(',', request.SearchFields) : null;
        var parameters = new (string Key, string? Value)[]
        {
            ("f", "json"),
            ("searchText", request.SearchText),
            ("layers", layers),
            ("searchFields", searchFields),
            ("contains", request.Contains ? "true" : "false"),
            ("sr", request.OutputCrs),
            ("layerDefs", request.LayerDefinitions),
            ("returnGeometry", request.IncludeGeometry ? "true" : "false"),
        };

        var body = await GeoServicesHttp.PostFormAsync(_http, path, parameters, cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, MapServerJsonContext.Default.MapServerFindResponse, "MapServer find");
    }

    /// <summary>Fetches legend swatches and labels for service layers (<c>/rest/services/{serviceId}/MapServer/legend</c>).</summary>
    public async Task<MapServerLegendResponse> GetLegendAsync(
        string serviceId,
        MapServerLegendRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var path = $"{BuildServiceBasePath(serviceId)}/legend";
        var query = new List<string> { "f=json" };
        if (request?.Size is { } size)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(size, 0);
            query.Add($"size={size.ToString(CultureInfo.InvariantCulture)}");
        }

        if (!string.IsNullOrWhiteSpace(request?.DynamicLayers))
        {
            query.Add($"dynamicLayers={Uri.EscapeDataString(request.DynamicLayers)}");
        }

        var body = await GeoServicesHttp.GetStringAsync(_http, $"{path}?{string.Join('&', query)}", cancellationToken).ConfigureAwait(false);
        return DeserializeOrThrow(body, MapServerJsonContext.Default.MapServerLegendResponse, "MapServer legend");
    }

    /// <summary>Fetches a cached raster map tile (<c>GET /rest/services/{serviceId}/MapServer/tile/{z}/{y}/{x}</c>).</summary>
    public async Task<MapServerTileResult> GetTileAsync(
        string serviceId,
        MapServerTileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfNegative(request.Z);
        ArgumentOutOfRangeException.ThrowIfNegative(request.Y);
        ArgumentOutOfRangeException.ThrowIfNegative(request.X);

        var path = $"{BuildServiceBasePath(serviceId)}/tile/{request.Z.ToString(CultureInfo.InvariantCulture)}/{request.Y.ToString(CultureInfo.InvariantCulture)}/{request.X.ToString(CultureInfo.InvariantCulture)}";
        using var response = await _http
            .GetAsync(GeoServicesHttp.CreateRequestUri(path), HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var mediaType = response.Content.Headers.ContentType?.MediaType ?? "image/png";
        if (!response.IsSuccessStatusCode || GeoServicesHttp.IsJsonMediaType(mediaType))
        {
            var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, body);
            throw new HonuaFeatureServerException(
                response.StatusCode,
                $"Expected an image tile response from MapServer tile endpoint, but received '{mediaType}'.",
                ColumnarStreamValidation.TruncateDiagnosticSnippet(body));
        }

        var bytes = await ReadBoundedBytesAsync(response, cancellationToken).ConfigureAwait(false);
        return new MapServerTileResult
        {
            Data = bytes,
            ContentType = mediaType,
            ETag = response.Headers.ETag?.ToString(),
        };
    }

    private async Task<byte[]> ReadBoundedBytesAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, _maxImageBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaFeatureServerResponseTooLargeException(
                response.StatusCode,
                GeoServicesHttp.RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
                _maxImageBytes,
                read.DeclaredContentLength);
        }

        using var buffer = read.Buffer!;
        return buffer.ToArray();
    }

    private static List<KeyValuePair<string, string>> BuildExportParameters(MapServerExportRequest request)
    {
        var pairs = new List<KeyValuePair<string, string>>
        {
            new("f", string.IsNullOrWhiteSpace(request.ResponseFormat) ? "image" : request.ResponseFormat),
            new("bbox", request.BoundingBox),
            new("size", $"{request.Width.ToString(CultureInfo.InvariantCulture)},{request.Height.ToString(CultureInfo.InvariantCulture)}"),
            new("dpi", request.Dpi.ToString(CultureInfo.InvariantCulture)),
            new("format", string.IsNullOrWhiteSpace(request.ImageFormat) ? "png" : request.ImageFormat),
            new("transparent", request.Transparent ? "true" : "false"),
        };

        AddOptional(pairs, "layers", request.Layers);
        AddOptional(pairs, "bboxSR", request.BoundingBoxCrs);
        AddOptional(pairs, "imageSR", request.ImageCrs);
        AddOptional(pairs, "bgColor", request.BackgroundColor);
        return pairs;
    }

    private static void AddOptional(List<KeyValuePair<string, string>> pairs, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            pairs.Add(new(key, value));
        }
    }

    private static string BuildServiceBasePath(string serviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        return $"/rest/services/{Uri.EscapeDataString(serviceId.Trim())}/MapServer";
    }

    private static T DeserializeOrThrow<T>(string body, JsonTypeInfo<T> typeInfo, string label)
        => JsonSerializer.Deserialize(body, typeInfo)
            ?? throw new InvalidDataException($"Server returned an empty {label} JSON response.");
}
