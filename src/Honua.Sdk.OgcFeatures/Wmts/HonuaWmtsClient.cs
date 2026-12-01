// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Internal.Ogc;
using Honua.Sdk.OgcFeatures.Wmts.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Wmts;

/// <summary>AOT-safe OGC WMTS 1.0.0 HTTP client.</summary>
public sealed class HonuaWmtsClient : IHonuaWmtsClient
{
    private readonly HttpClient _http;
    private readonly HonuaWmtsClientOptions _options;

    /// <summary>Initializes a new <see cref="HonuaWmtsClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaWmtsClient(HttpClient httpClient, IOptions<HonuaWmtsClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaWmtsClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaWmtsClient(HttpClient httpClient, HonuaWmtsClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaWmtsClientOptions();
    }

    /// <summary>Fetches and parses WMTS 1.0.0 <c>GetCapabilities</c> XML for a Honua service.</summary>
    public async Task<WmtsCapabilities> GetCapabilitiesAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
    {
        var uri = BuildQueryUri(serviceId,
        [
            ("SERVICE", "WMTS"),
            ("REQUEST", "GetCapabilities"),
            ("VERSION", "1.0.0"),
        ]);

        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var body = await ReadTextOrThrowAsync(response, _options.MaxCapabilitiesBytes, cancellationToken).ConfigureAwait(false);
        EnsureNotWmtsException(response, body);
        return WmtsXmlParser.ParseCapabilities(body);
    }

    /// <summary>Fetches a single raster tile via WMTS 1.0.0 <c>GetTile</c>.</summary>
    public async Task<WmtsTileResult> GetTileAsync(
        string serviceId,
        WmtsGetTileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateTileRequest(request);
        var query = BuildGetTileQuery(request);

        using var response = await _http
            .GetAsync(BuildQueryUri(serviceId, query), HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var contentType = response.Content.Headers.ContentType?.MediaType ?? request.Format;
        if (!response.IsSuccessStatusCode || IsXmlMediaType(contentType))
        {
            var body = await ReadTextOrThrowAsync(response, _options.MaxCapabilitiesBytes, cancellationToken).ConfigureAwait(false);
            EnsureNotWmtsException(response, body);
            throw new HonuaWmtsException(
                response.StatusCode,
                $"WMTS GetTile returned unexpected XML response ({contentType}).",
                responseBody: body,
                failureReceipt: HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }

        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, _options.MaxTileBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaWmtsException(
                response.StatusCode,
                $"WMTS tile exceeded maximum allowed size of {_options.MaxTileBytes} bytes.");
        }

        using var tileStream = read.Buffer!;
        return new WmtsTileResult
        {
            Data = tileStream.ToArray(),
            ContentType = contentType,
            ETag = response.Headers.ETag?.ToString(),
        };
    }

    private static void ValidateTileRequest(WmtsGetTileRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Layer);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TileMatrixSet);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TileMatrix);
        ArgumentOutOfRangeException.ThrowIfNegative(request.TileRow);
        ArgumentOutOfRangeException.ThrowIfNegative(request.TileCol);
    }

    private static List<(string Key, string? Value)> BuildGetTileQuery(WmtsGetTileRequest request)
    {
        var query = new List<(string Key, string? Value)>
        {
            ("SERVICE", "WMTS"),
            ("REQUEST", "GetTile"),
            ("VERSION", "1.0.0"),
            ("LAYER", request.Layer),
            ("STYLE", string.IsNullOrWhiteSpace(request.Style) ? "default" : request.Style),
            ("TILEMATRIXSET", request.TileMatrixSet),
            ("TILEMATRIX", request.TileMatrix),
            ("TILEROW", request.TileRow.ToString(CultureInfo.InvariantCulture)),
            ("TILECOL", request.TileCol.ToString(CultureInfo.InvariantCulture)),
            ("FORMAT", string.IsNullOrWhiteSpace(request.Format) ? "image/png" : request.Format),
        };

        if (request.Dimensions is not null)
        {
            foreach (var (key, value) in request.Dimensions)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    query.Add((key, value));
                }
            }
        }

        return query;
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
            throw new HonuaWmtsException(
                response.StatusCode,
                $"WMTS response exceeded maximum allowed size of {maxBytes} bytes.");
        }

        return read.Text ?? string.Empty;
    }

    private static void EnsureNotWmtsException(HttpResponseMessage response, string body)
    {
        if (OwsExceptionReportParser.TryParse(body) is { } ows)
        {
            throw new HonuaWmtsException(
                response.StatusCode,
                ows.ExceptionText ?? ows.ExceptionCode,
                ows.ExceptionCode,
                ows.Locator,
                body,
                HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaWmtsException(
                response.StatusCode,
                $"WMTS request failed with HTTP {(int)response.StatusCode}.",
                responseBody: body,
                failureReceipt: HonuaFailureReceiptFactory.FromHttpResponse(response, body));
        }
    }

    private static bool IsXmlMediaType(string? mediaType)
        => mediaType is not null && mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase);
}
