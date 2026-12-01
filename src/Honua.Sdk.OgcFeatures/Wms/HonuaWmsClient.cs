// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Wms.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Wms;

/// <summary>AOT-safe OGC WMS 1.3.0 / 1.1.1 HTTP client.</summary>
public sealed class HonuaWmsClient : IHonuaWmsClient
{
    private readonly HttpClient _http;
    private readonly HonuaWmsClientOptions _options;

    /// <summary>Initializes a new <see cref="HonuaWmsClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaWmsClient(HttpClient httpClient, IOptions<HonuaWmsClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaWmsClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaWmsClient(HttpClient httpClient, HonuaWmsClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaWmsClientOptions();
    }

    /// <summary>Fetches and parses WMS <c>GetCapabilities</c> XML for a Honua service.</summary>
    public async Task<WmsCapabilities> GetCapabilitiesAsync(
        string serviceId,
        string? version = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveVersion = string.IsNullOrWhiteSpace(version) ? _options.DefaultVersion : version.Trim();
        var uri = BuildQueryUri(serviceId,
        [
            ("SERVICE", "WMS"),
            ("REQUEST", "GetCapabilities"),
            ("VERSION", effectiveVersion),
        ]);

        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await ReadTextOrThrowAsync(response, _options.MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
        EnsureNotWmsException(response, body);
        return WmsXmlParser.ParseCapabilities(body);
    }

    /// <summary>Renders a map image via WMS <c>GetMap</c>.</summary>
    public async Task<WmsMapImage> GetMapAsync(
        string serviceId,
        WmsGetMapRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateMapDimensions(request.Layers, request.BoundingBox, request.Width, request.Height);

        var version = string.IsNullOrWhiteSpace(request.Version) ? _options.DefaultVersion : request.Version.Trim();
        var query = BuildGetMapQuery(request, version);

        using var response = await _http
            .GetAsync(BuildQueryUri(serviceId, query), HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var contentType = response.Content.Headers.ContentType?.MediaType ?? request.Format;
        if (!response.IsSuccessStatusCode || IsXmlMediaType(contentType))
        {
            var body = await ReadTextOrThrowAsync(response, _options.MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
            EnsureNotWmsException(response, body);
            throw new HonuaWmsException(
                response.StatusCode,
                $"WMS GetMap returned unexpected XML response ({contentType}).",
                responseBody: body,
                failureReceipt: HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }

        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, _options.MaxImageBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaWmsException(
                response.StatusCode,
                $"WMS GetMap image exceeded maximum allowed size of {_options.MaxImageBytes} bytes.");
        }

        using var imageStream = read.Buffer!;
        return new WmsMapImage
        {
            Data = imageStream.ToArray(),
            ContentType = contentType,
            Width = request.Width,
            Height = request.Height,
        };
    }

    private static List<(string Key, string? Value)> BuildGetMapQuery(WmsGetMapRequest request, string version)
    {
        var crsKey = IsWms111(version) ? "SRS" : "CRS";
        var styles = request.Styles is { Count: > 0 } ? string.Join(',', request.Styles) : string.Empty;
        return
        [
            ("SERVICE", "WMS"),
            ("REQUEST", "GetMap"),
            ("VERSION", version),
            ("LAYERS", string.Join(',', request.Layers)),
            ("STYLES", styles),
            (crsKey, request.Crs),
            ("BBOX", request.BoundingBox),
            ("WIDTH", request.Width.ToString(CultureInfo.InvariantCulture)),
            ("HEIGHT", request.Height.ToString(CultureInfo.InvariantCulture)),
            ("FORMAT", request.Format),
            ("TRANSPARENT", request.Transparent ? "TRUE" : "FALSE"),
            ("BGCOLOR", request.BackgroundColor),
            ("TIME", request.Time),
            ("CQL_FILTER", request.CqlFilter),
        ];
    }

    /// <summary>Queries feature attributes at a pixel coordinate via WMS <c>GetFeatureInfo</c>.</summary>
    public async Task<WmsFeatureInfoResult> GetFeatureInfoAsync(
        string serviceId,
        WmsGetFeatureInfoRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateMapDimensions(request.Layers, request.BoundingBox, request.Width, request.Height);
        ArgumentOutOfRangeException.ThrowIfNegative(request.Column);
        ArgumentOutOfRangeException.ThrowIfNegative(request.Row);

        var version = string.IsNullOrWhiteSpace(request.Version) ? _options.DefaultVersion : request.Version.Trim();
        var is111 = IsWms111(version);
        var queryLayers = request.QueryLayers is { Count: > 0 } ? request.QueryLayers : request.Layers;

        var query = new List<(string Key, string? Value)>
        {
            ("SERVICE", "WMS"),
            ("REQUEST", "GetFeatureInfo"),
            ("VERSION", version),
            ("LAYERS", string.Join(',', request.Layers)),
            ("QUERY_LAYERS", string.Join(',', queryLayers)),
            ("STYLES", string.Empty),
            (is111 ? "SRS" : "CRS", request.Crs),
            ("BBOX", request.BoundingBox),
            ("WIDTH", request.Width.ToString(CultureInfo.InvariantCulture)),
            ("HEIGHT", request.Height.ToString(CultureInfo.InvariantCulture)),
            (is111 ? "X" : "I", request.Column.ToString(CultureInfo.InvariantCulture)),
            (is111 ? "Y" : "J", request.Row.ToString(CultureInfo.InvariantCulture)),
            ("INFO_FORMAT", request.InfoFormat),
            ("FEATURE_COUNT", Math.Max(1, request.FeatureCount).ToString(CultureInfo.InvariantCulture)),
        };

        using var response = await _http
            .GetAsync(BuildQueryUri(serviceId, query), HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var body = await ReadTextOrThrowAsync(response, _options.MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
        EnsureNotWmsException(response, body);

        var contentType = response.Content.Headers.ContentType?.MediaType ?? request.InfoFormat;
        JsonElement? parsedJson = contentType.Contains("json", StringComparison.OrdinalIgnoreCase)
            ? TryParseJson(body)
            : null;

        return new WmsFeatureInfoResult
        {
            Content = body,
            ContentType = contentType,
            Json = parsedJson,
        };
    }

    private Uri BuildQueryUri(string serviceId, IEnumerable<(string Key, string? Value)> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        var endpointPath = _options.EndpointPathTemplate.Replace(
            "{serviceId}",
            Uri.EscapeDataString(serviceId.Trim()),
            StringComparison.Ordinal);

        var parts = new List<string>();
        foreach (var (key, value) in parameters)
        {
            if (value is null)
            {
                continue;
            }

            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
        }

        var separator = endpointPath.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        return new Uri($"{endpointPath}{separator}{string.Join('&', parts)}", UriKind.RelativeOrAbsolute);
    }

    private static async Task<string> ReadTextOrThrowAsync(
        HttpResponseMessage response,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaWmsException(
                response.StatusCode,
                $"WMS response exceeded maximum allowed size of {maxBytes} bytes.");
        }

        return read.Text ?? string.Empty;
    }

    private static void EnsureNotWmsException(HttpResponseMessage response, string body)
    {
        if (WmsXmlParser.TryParseServiceException(body) is { } serviceException)
        {
            throw new HonuaWmsException(
                response.StatusCode,
                serviceException.Message,
                serviceException.Code,
                body,
                HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaWmsException(
                response.StatusCode,
                $"WMS request failed with HTTP {(int)response.StatusCode}.",
                responseBody: body,
                failureReceipt: HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }
    }

    private static void ValidateMapDimensions(IReadOnlyList<string> layers, string bbox, int width, int height)
    {
        if (layers is null || layers.Count == 0)
        {
            throw new ArgumentException("At least one WMS layer name is required.", nameof(layers));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(bbox);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);
    }

    private static bool IsWms111(string version)
        => string.Equals(version, "1.1.1", StringComparison.OrdinalIgnoreCase);

    private static bool IsXmlMediaType(string? mediaType)
        => mediaType is not null
            && (mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase)
                || mediaType.Contains("se_xml", StringComparison.OrdinalIgnoreCase));

    private static JsonElement? TryParseJson(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
