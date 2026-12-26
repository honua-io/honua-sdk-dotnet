// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Coverages.Internal;

namespace Honua.Sdk.Coverages.Elevation;

/// <summary>AOT-safe HTTP client for Honua point and profile elevation endpoints.</summary>
public sealed class HonuaElevationClient : IHonuaElevationClient, IHonuaElevationDataClient
{
    private const long DefaultMaxResponseBytes = 16L * 1024 * 1024;
    private const string EpsgPrefix = "EPSG:";
    private static readonly ElevationDataCapabilities Capabilities = new()
    {
        SupportsPointSampling = true,
        SupportsBatchSampling = true,
        SupportsProfileSampling = true,
        SupportsOutputUnits = false,
        SupportsVerticalDatum = false,
        SupportsResolutionMetadata = false,
        NativeSurface = "honua-server-elevation",
    };

    private readonly HttpClient _http;
    private readonly long _maxResponseBytes;

    /// <summary>Initializes a new <see cref="HonuaElevationClient"/> with an <see cref="HttpClient"/> and optional response byte cap.</summary>
    public HonuaElevationClient(HttpClient httpClient, long maxResponseBytes = DefaultMaxResponseBytes)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxResponseBytes);
        _maxResponseBytes = maxResponseBytes;
    }

    /// <summary>Stable provider name for diagnostics and adapter selection.</summary>
    public string ProviderName => "honua-elevation";

    /// <summary>Provider capabilities supported by the Honua elevation HTTP API.</summary>
    public ElevationDataCapabilities ElevationCapabilities => Capabilities;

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

    /// <summary>Samples elevation at points or along a GeoJSON LineString / single-path polyline using the Honua elevation HTTP API.</summary>
    public async Task<ElevationSamplingResponse> SampleElevationAsync(
        ElevationSamplingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var datasetId = ResolveDatasetId(request.Source);
        var hasPath = request.PathGeometry is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) };
        var hasPoints = request.Points.Count > 0;
        if (!hasPath && !hasPoints)
        {
            throw new ArgumentException("Elevation sampling request must include at least one point or a PathGeometry.", nameof(request));
        }

        var samples = new List<ElevationSample>();
        if (hasPoints)
        {
            await AppendPointSamplesAsync(datasetId, request, samples, cancellationToken).ConfigureAwait(false);
        }

        if (hasPath)
        {
            await AppendProfileSamplesAsync(datasetId, request, samples, cancellationToken).ConfigureAwait(false);
        }

        return new ElevationSamplingResponse
        {
            Source = request.Source,
            Samples = samples,
        };
    }

    private async Task AppendPointSamplesAsync(
        string datasetId,
        ElevationSamplingRequest request,
        List<ElevationSample> samples,
        CancellationToken cancellationToken)
    {
        foreach (var point in request.Points)
        {
            var valueRequest = new ElevationValueRequest
            {
                X = point.X,
                Y = point.Y,
                Srid = NormalizeSrid(point.Crs),
            };
            var response = await GetValueAsync(datasetId, valueRequest, cancellationToken).ConfigureAwait(false);
            var isNoData = response.NoData || response.OutOfBounds;
            if (!request.IncludeNoData && isNoData)
            {
                continue;
            }

            samples.Add(new ElevationSample
            {
                Location = point,
                Elevation = isNoData ? null : response.Elevation,
                Unit = response.Source?.VerticalUnit,
                VerticalDatum = response.Source?.VerticalDatum,
                IsNoData = isNoData,
            });
        }
    }

    private async Task AppendProfileSamplesAsync(
        string datasetId,
        ElevationSamplingRequest request,
        List<ElevationSample> samples,
        CancellationToken cancellationToken)
    {
        var (wkt, startPoint) = ExtractLineStringWkt(request.PathGeometry!.Value, request.PathCrs);
        var profileRequest = new ElevationProfileRequest
        {
            LineWkt = wkt,
            IntervalMeters = request.SampleDistance,
            Srid = NormalizeSrid(request.PathCrs),
        };
        var response = await GetProfileAsync(datasetId, profileRequest, cancellationToken).ConfigureAwait(false);
        foreach (var sample in response.Samples)
        {
            if (!request.IncludeNoData && sample.NoData)
            {
                continue;
            }

            samples.Add(new ElevationSample
            {
                Location = startPoint,
                Elevation = sample.NoData ? null : sample.Elevation,
                Unit = response.Source?.VerticalUnit,
                VerticalDatum = response.Source?.VerticalDatum,
                DistanceAlong = sample.DistanceMeters,
                IsNoData = sample.NoData,
            });
        }
    }

    private static string ResolveDatasetId(SpatialDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var id = source.DatasetId
            ?? source.CollectionId
            ?? source.LayerId?.ToString(CultureInfo.InvariantCulture)
            ?? source.ServiceId
            ?? source.RasterId;

        return string.IsNullOrWhiteSpace(id)
            ? throw new ArgumentException("Elevation source must provide a DatasetId (or CollectionId / LayerId / ServiceId / RasterId).", nameof(source))
            : id;
    }

    private static string? NormalizeSrid(string? crs)
    {
        if (string.IsNullOrWhiteSpace(crs))
        {
            return null;
        }

        var trimmed = crs.Trim();
        var numeric = trimmed.StartsWith(EpsgPrefix, StringComparison.OrdinalIgnoreCase)
            ? trimmed[EpsgPrefix.Length..]
            : trimmed;
        return int.TryParse(numeric, NumberStyles.Integer, CultureInfo.InvariantCulture, out var srid) && srid > 0
            ? srid.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    private static (string Wkt, SpatialDataPoint Start) ExtractLineStringWkt(JsonElement geometry, string? crs)
    {
        var coords = ResolveLineCoordinates(geometry);
        if (coords.GetArrayLength() < 2)
        {
            throw new ArgumentException("PathGeometry LineString must contain at least two coordinates.", nameof(geometry));
        }

        var formatted = new List<string>(coords.GetArrayLength());
        SpatialDataPoint? start = null;
        foreach (var item in coords.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2)
            {
                throw new ArgumentException("PathGeometry coordinates must be [x, y] arrays.", nameof(geometry));
            }

            var x = item[0].GetDouble();
            var y = item[1].GetDouble();
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                throw new ArgumentOutOfRangeException(nameof(geometry), "PathGeometry coordinates must be finite numbers.");
            }

            start ??= new SpatialDataPoint { X = x, Y = y, Crs = crs };
            formatted.Add(FormattableString.Invariant($"{x:R} {y:R}"));
        }

        return ($"LINESTRING ({string.Join(", ", formatted)})", start!);
    }

    private static JsonElement ResolveLineCoordinates(JsonElement geometry)
    {
        if (geometry.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("PathGeometry must be a GeoJSON LineString or a JSON object with a single path.", nameof(geometry));
        }

        if (geometry.TryGetProperty("type", out var typeProp)
            && string.Equals(typeProp.GetString(), "LineString", StringComparison.OrdinalIgnoreCase)
            && geometry.TryGetProperty("coordinates", out var coordinates)
            && coordinates.ValueKind == JsonValueKind.Array)
        {
            return coordinates;
        }

        if (geometry.TryGetProperty("paths", out var paths)
            && paths.ValueKind == JsonValueKind.Array
            && paths.GetArrayLength() == 1
            && paths[0].ValueKind == JsonValueKind.Array)
        {
            return paths[0];
        }

        throw new ArgumentException("PathGeometry must be a GeoJSON LineString or a single-path polyline object.", nameof(geometry));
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
