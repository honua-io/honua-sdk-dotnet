// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Coverages.Internal;

namespace Honua.Sdk.Coverages.Elevation;

/// <summary>AOT-safe HTTP client for Honua point and profile elevation endpoints.</summary>
public sealed class HonuaElevationClient : IHonuaElevationClient
{
    private const long DefaultMaxResponseBytes = 16L * 1024 * 1024;
    private readonly HttpClient _http;
    private readonly long _maxResponseBytes;

    /// <summary>Initializes a new <see cref="HonuaElevationClient"/> with an <see cref="HttpClient"/> and optional response byte cap.</summary>
    public HonuaElevationClient(HttpClient httpClient, long maxResponseBytes = DefaultMaxResponseBytes)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResponseBytes);
        _maxResponseBytes = maxResponseBytes;
    }

    /// <summary>Samples elevation at a single coordinate (<c>GET /elevation/{datasetId}/value</c>).</summary>
    public Task<ElevationValueResponse> GetValueAsync(
        string datasetId,
        ElevationValueRequest request,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(datasetId, nameof(datasetId));
        ArgumentNullException.ThrowIfNull(request);
        if (!double.IsFinite(request.X) || !double.IsFinite(request.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Coordinates X and Y must be finite numbers.");
        }

        var parts = new List<string>
        {
            $"x={Uri.EscapeDataString(request.X.ToString(CultureInfo.InvariantCulture))}",
            $"y={Uri.EscapeDataString(request.Y.ToString(CultureInfo.InvariantCulture))}",
        };
        AddQueryParam(parts, "srid", request.Srid);
        AddQueryParam(parts, "mosaicRule", request.MosaicRule);
        return GetJsonAsync(
            $"/elevation/{escaped}/value?{string.Join('&', parts)}",
            ElevationJsonContext.Default.ElevationValueResponse,
            cancellationToken);
    }

    /// <summary>Samples elevation along a WKT LineString (<c>GET /elevation/{datasetId}/profile</c>).</summary>
    public Task<ElevationProfileResponse> GetProfileAsync(
        string datasetId,
        ElevationProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(datasetId, nameof(datasetId));
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.LineWkt);
        var parts = BuildProfileQuery(request);
        return GetJsonAsync(
            $"/elevation/{escaped}/profile?{string.Join('&', parts)}",
            ElevationJsonContext.Default.ElevationProfileResponse,
            cancellationToken);
    }

    private static List<string> BuildProfileQuery(ElevationProfileRequest request)
    {
        var parts = new List<string> { $"line={Uri.EscapeDataString(request.LineWkt.Trim())}" };
        if (request.SampleCount is { } sampleCount)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(sampleCount, 2, nameof(request));
            parts.Add($"sampleCount={sampleCount.ToString(CultureInfo.InvariantCulture)}");
        }

        if (request.IntervalMeters is { } interval)
        {
            if (!double.IsFinite(interval) || interval <= 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(request), interval, "IntervalMeters must be a positive finite value.");
            }

            parts.Add($"interval={Uri.EscapeDataString(interval.ToString(CultureInfo.InvariantCulture))}");
        }

        AddQueryParam(parts, "srid", request.Srid);
        AddQueryParam(parts, "mosaicRule", request.MosaicRule);
        return parts;
    }

    private async Task<T> GetJsonAsync<T>(string relativeUrl, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(relativeUrl, UriKind.Relative));
        httpRequest.Headers.Accept.ParseAdd("application/json");
        using var response = await _http.SendOrFailAsync(httpRequest, cancellationToken).ConfigureAwait(false);
        var read = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, _maxResponseBytes, cancellationToken)
            .ConfigureAwait(false);
        if (read.Exceeded)
        {
            throw new HonuaHttpException(
                $"Elevation response exceeded maximum allowed size of {_maxResponseBytes} bytes.",
                HonuaHttpFailure.ResponseTooLarge(response));
        }

        var body = read.Text ?? string.Empty;
        HttpProblemResponse.EnsureSuccess(response, body, "Elevation request failed");
        return HonuaResponseReader.Default.Read(body, typeInfo, "Elevation response");
    }

    private static void AddQueryParam(List<string> parts, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add($"{name}={Uri.EscapeDataString(value.Trim())}");
        }
    }
}
