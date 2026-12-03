// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Maps.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Maps;

/// <summary>AOT-safe OGC API Maps HTTP client for dataset, collection, and styled map rendering.</summary>
public sealed class HonuaOgcMapsClient : IHonuaOgcMapsClient
{
    private readonly HttpClient _http;
    private readonly HonuaOgcMapsClientOptions _options;
    private readonly string _basePath;

    /// <summary>Initializes a new <see cref="HonuaOgcMapsClient"/> using DI-managed <see cref="HttpClient"/> and options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaOgcMapsClient(HttpClient httpClient, IOptions<HonuaOgcMapsClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new <see cref="HonuaOgcMapsClient"/> with an <see cref="HttpClient"/> and optional configuration.</summary>
    public HonuaOgcMapsClient(HttpClient httpClient, HonuaOgcMapsClientOptions? options = null)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? new HonuaOgcMapsClientOptions();
        _basePath = NormalizeBasePath(_options.BasePath);
    }

    /// <summary>Retrieves the OGC API Maps landing page metadata.</summary>
    public Task<OgcMapsLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default)
        => GetMetadataJsonAsync(
            $"{(_basePath.Length == 0 ? string.Empty : _basePath)}?f=json",
            OgcMapsJsonContext.Default.OgcMapsLandingPage,
            "landing page",
            cancellationToken);

    /// <summary>Retrieves the OGC API Maps conformance declaration.</summary>
    public Task<OgcMapsConformance> GetConformanceAsync(CancellationToken cancellationToken = default)
        => GetMetadataJsonAsync(
            $"{_basePath}/conformance?f=json",
            OgcMapsJsonContext.Default.OgcMapsConformance,
            "conformance",
            cancellationToken);

    /// <summary>Renders a dataset-level map image across one or more collections.</summary>
    public Task<OgcMapImage> GetMapAsync(OgcMapRequest? request = null, CancellationToken cancellationToken = default)
        => SendMapRequestAsync(collectionId: null, request ?? new OgcMapRequest(), cancellationToken);

    /// <summary>Renders a map image for a specific collection and optional style.</summary>
    public Task<OgcMapImage> GetCollectionMapAsync(
        string collectionId,
        OgcMapRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        return SendMapRequestAsync(collectionId, request ?? new OgcMapRequest(), cancellationToken);
    }

    private async Task<T> GetMetadataJsonAsync<T>(
        string path,
        JsonTypeInfo<T> typeInfo,
        string label,
        CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(path.Length == 0 ? "/" : path, UriKind.RelativeOrAbsolute));
        httpRequest.Headers.Accept.ParseAdd("application/json");
        using var response = await _http
            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var body = await ReadTextAsync(response, _options.MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);

        try
        {
            return JsonSerializer.Deserialize(body, typeInfo)
                ?? throw new HonuaOgcMapsException(HttpStatusCode.OK, $"OGC API Maps {label} response was empty.", body);
        }
        catch (JsonException ex)
        {
            throw new HonuaOgcMapsException(HttpStatusCode.OK, $"Invalid OGC API Maps {label} JSON: {ex.Message}", body);
        }
    }

    private async Task<OgcMapImage> SendMapRequestAsync(
        string? collectionId,
        OgcMapRequest request,
        CancellationToken cancellationToken)
    {
        ValidateDimensions(request);
        var uri = BuildMapUri(collectionId, request);
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, uri);
        var accept = ResolveAcceptMediaType(request.Format);
        httpRequest.Headers.Accept.ParseAdd(accept);

        using var response = await _http
            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await ReadTextAsync(response, _options.MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(response, errorBody);
        }

        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, _options.MaxImageBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaOgcMapsException(
                response.StatusCode,
                $"OGC API Maps image exceeded maximum allowed size of {_options.MaxImageBytes} bytes.");
        }

        using var buffer = read.Buffer!;
        return new OgcMapImage
        {
            Data = buffer.ToArray(),
            ContentType = response.Content.Headers.ContentType?.MediaType ?? accept,
            Width = request.Width,
            Height = request.Height,
        };
    }

    private Uri BuildMapUri(string? collectionId, OgcMapRequest request)
    {
        var collectionPart = collectionId is not null
            ? $"/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}"
            : string.Empty;
        var stylePart = !string.IsNullOrWhiteSpace(request.StyleId)
            ? $"/styles/{HonuaPathSegment.Escape(request.StyleId, nameof(request))}"
            : string.Empty;
        var path = $"{_basePath}{collectionPart}{stylePart}/map";
        var query = BuildQueryParts(request);
        return new Uri(query.Count > 0 ? $"{path}?{string.Join('&', query)}" : path, UriKind.RelativeOrAbsolute);
    }

    private static List<string> BuildQueryParts(OgcMapRequest request)
    {
        var parts = new List<string>();
        AddIfValue(parts, "f", ResolveShortFormat(request.Format));
        AddIfValue(parts, "bbox", request.Bbox);
        AddIfValue(parts, "bbox-crs", request.BboxCrs);
        AddIfValue(parts, "crs", request.Crs);
        if (request.Width.HasValue)
        {
            parts.Add($"width={request.Width.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        if (request.Height.HasValue)
        {
            parts.Add($"height={request.Height.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        if (request.Transparent.HasValue)
        {
            parts.Add($"transparent={(request.Transparent.Value ? "true" : "false")}");
        }

        if (request.Collections is { Count: > 0 })
        {
            var joined = string.Join(',', request.Collections.Where(static c => !string.IsNullOrWhiteSpace(c)).Select(static c => c.Trim()));
            AddIfValue(parts, "collections", joined);
        }

        AddIfValue(parts, "datetime", request.DateTime);
        AddExtraParameters(parts, request.ExtraParameters);
        return parts;
    }

    private static void ValidateDimensions(OgcMapRequest request)
    {
        if (request.Width.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Width.Value, 0, nameof(request));
        }

        if (request.Height.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.Height.Value, 0, nameof(request));
        }
    }

    private static string? ResolveShortFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return null;
        }

        return format.Trim().ToUpperInvariant() switch
        {
            "IMAGE/PNG" => "png",
            "IMAGE/JPEG" => "jpeg",
            "IMAGE/JPG" => "jpg",
            "IMAGE/TIFF" => "tiff",
            "IMAGE/TIF" => "tif",
            _ => format.Trim(),
        };
    }

    private static string ResolveAcceptMediaType(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return "image/png";
        }

        return format.Trim().ToUpperInvariant() switch
        {
            "PNG" => "image/png",
            "JPEG" or "JPG" => "image/jpeg",
            "TIFF" or "TIF" => "image/tiff",
            _ => format.Trim(),
        };
    }

    private static void AddIfValue(List<string> parts, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value.Trim())}");
        }
    }

    private static void AddExtraParameters(List<string> parts, IReadOnlyDictionary<string, string>? extra)
    {
        if (extra is null || extra.Count == 0)
        {
            return;
        }

        foreach (var (key, value) in extra)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                parts.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value ?? string.Empty)}");
            }
        }
    }

    private static string NormalizeBasePath(string? basePath)
    {
        if (string.IsNullOrWhiteSpace(basePath))
        {
            return string.Empty;
        }

        var trimmed = basePath.Trim().TrimEnd('/');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return trimmed[0] == '/' ? trimmed : "/" + trimmed;
    }

    private static async Task<string> ReadTextAsync(HttpResponseMessage response, long maxBytes, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaOgcMapsException(
                response.StatusCode,
                $"OGC API Maps response exceeded maximum allowed size of {maxBytes} bytes.");
        }

        return read.Text ?? string.Empty;
    }

    private static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var message = HonuaProblemDetailsParser.ResolveMessage(
            body,
            $"OGC API Maps request failed with HTTP {(int)response.StatusCode}.",
            out _);
        throw new HonuaOgcMapsException(
            response.StatusCode,
            message,
            body,
            HonuaFailureReceiptFactory.FromHttpResponse(response, body));
    }
}
