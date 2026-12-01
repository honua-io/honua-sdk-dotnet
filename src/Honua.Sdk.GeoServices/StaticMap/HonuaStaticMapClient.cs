// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.GeoServices.StaticMap;

/// <summary>Typed HTTP client for Honua StaticMap rendering (<c>/static/{serviceId}/...</c>).</summary>
public sealed class HonuaStaticMapClient : IHonuaStaticMapClient
{
    /// <summary>Default maximum static map image payload size in bytes (32 MiB).</summary>
    public const long DefaultMaxResponseBytes = 32L * 1024 * 1024;

    private const long MaxErrorBodyBytes = 1024L * 1024;
    private readonly HttpClient _http;
    private readonly long _maxResponseBytes;

    /// <summary>Initializes a new instance of <see cref="HonuaStaticMapClient"/> using DI options.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaStaticMapClient(HttpClient httpClient, IOptions<HonuaGeoServicesClientOptions> options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    internal HonuaStaticMapClient(HttpClient httpClient, HonuaGeoServicesClientOptions options)
        : this(httpClient, (options ?? throw new ArgumentNullException(nameof(options))).StaticMapMaxResponseBytes)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaStaticMapClient"/> with an optional image byte cap.</summary>
    public HonuaStaticMapClient(HttpClient httpClient, long maxResponseBytes = DefaultMaxResponseBytes)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxResponseBytes, 0L);
        _maxResponseBytes = maxResponseBytes;
    }

    /// <summary>Builds the validated StaticMap request URI for a center+zoom or bounding-box request.</summary>
    public Uri BuildUrl(StaticMapRequest request)
        => StaticMapUrlBuilder.BuildUri(_http.BaseAddress, request);

    /// <summary>Fetches a bounded static map image from <c>GET /static/{serviceId}/...</c>; dispose the returned result when done.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "MemoryStream ownership is transferred to StaticMapImageResult.")]
    public async Task<StaticMapImageResult> GetMapAsync(
        StaticMapRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var maxBytes = ResolveMaxBytes(request.MaxResponseBytes);
        var requestUri = BuildUrl(request);

        using var message = CreateHttpRequest(requestUri, request.IfNoneMatch);
        using var response = await _http
            .SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);

        var eTag = response.Headers.ETag?.ToString();
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            return StaticMapImageResult.NotModified(eTag);
        }

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (!response.IsSuccessStatusCode || IsJsonMediaType(contentType))
        {
            await ThrowErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var read = await BoundedHttpContentReader
            .TryReadBytesAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaFeatureServerResponseTooLargeException(
                response.StatusCode,
                GeoServicesHttp.RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
                maxBytes,
                read.DeclaredContentLength);
        }

        return new StaticMapImageResult(read.Buffer!, contentType, eTag);
    }

    private long ResolveMaxBytes(long? overrideBytes)
    {
        if (!overrideBytes.HasValue)
        {
            return _maxResponseBytes;
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(overrideBytes.Value, 0L, nameof(StaticMapRequest.MaxResponseBytes));
        return overrideBytes.Value;
    }

    private static HttpRequestMessage CreateHttpRequest(Uri requestUri, string? ifNoneMatch)
    {
        var message = new HttpRequestMessage(HttpMethod.Get, requestUri);
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
        {
            return message;
        }

        if (!EntityTagHeaderValue.TryParse(ifNoneMatch.Trim(), out var parsedTag))
        {
            message.Dispose();
            throw new ArgumentException("IfNoneMatch must be a valid HTTP entity tag (for example \"abc\").", nameof(ifNoneMatch));
        }

        message.Headers.IfNoneMatch.Add(parsedTag);
        return message;
    }

    private static async Task ThrowErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, MaxErrorBodyBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaFeatureServerResponseTooLargeException(
                response.StatusCode,
                GeoServicesHttp.RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
                MaxErrorBodyBytes,
                read.DeclaredContentLength);
        }

        var body = read.Text ?? string.Empty;
        if (response.IsSuccessStatusCode && GeoServicesHttp.TryExtractGeoServicesError(body, response) is { } geoError)
        {
            throw geoError;
        }

        var message = ExtractErrorMessage(body)
            ?? (response.IsSuccessStatusCode
                ? "StaticMap endpoint returned JSON instead of an image payload."
                : response.ReasonPhrase ?? "StaticMap request failed.");

        throw new HonuaFeatureServerException(
            response.StatusCode,
            message,
            body,
            null,
            null,
            HonuaFailureReceiptFactory.FromHttpResponse(response, body))
        {
            RetryAfter = GeoServicesHttp.TryGetRetryAfter(response),
        };
    }

    private static string? ExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (TryGetString(doc.RootElement, "detail") is { } detail)
            {
                return detail;
            }

            if (TryGetString(doc.RootElement, "title") is { } title)
            {
                return title;
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return GeoServicesHttp.TryExtractErrorMessage(body);
    }

    private static string? TryGetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var prop)
           && prop.ValueKind == JsonValueKind.String
           && !string.IsNullOrWhiteSpace(prop.GetString())
            ? prop.GetString()
            : null;

    private static bool IsJsonMediaType(string? mediaType)
        => string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase)
           || string.Equals(mediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase);
}
