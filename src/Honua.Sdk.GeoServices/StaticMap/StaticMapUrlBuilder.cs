// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.GeoServices.StaticMap;

internal static class StaticMapUrlBuilder
{
    internal const int MinDimension = 1;
    internal const int MaxDimension = 4096;
    internal const int MinZoom = 0;
    internal const int MaxZoom = 22;
    internal const int DefaultDpi = 72;
    internal const int MaxMarkers = 100;
    internal const int MinPathVertices = 2;
    internal const int MaxPathVertices = 500;
    internal const long MaxRenderPixels = 64_000_000;
    private const double MinLongitude = -180.0;
    private const double MaxLongitude = 180.0;
    private const double MinLatitude = -90.0;
    private const double MaxLatitude = 90.0;
    private const string DefaultPathColor = "#FF0000";
    private const float DefaultPathStrokeWidth = 2f;

    internal static Uri BuildUri(Uri? baseAddress, StaticMapRequest request)
    {
        var relativePath = BuildRelativePath(request);
        if (baseAddress is null)
        {
            return new Uri(relativePath, UriKind.Relative);
        }

        var root = new Uri(baseAddress.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
        return new Uri(root, relativePath.TrimStart('/'));
    }

    internal static string BuildRelativePath(StaticMapRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateDimensionsAndDpi(request);

        var escapedServiceId = HonuaPathSegment.Escape(request.ServiceId, nameof(request.ServiceId));
        var formatSegment = FormatToWire(request.Format);
        var geometrySegment = FormatGeometrySegment(request);
        var path = $"/static/{escapedServiceId}/{geometrySegment}/{request.Width.ToString(CultureInfo.InvariantCulture)}x{request.Height.ToString(CultureInfo.InvariantCulture)}.{formatSegment}";
        var query = BuildQueryString(request);
        return query.Length == 0 ? path : $"{path}?{query}";
    }

    private static string FormatGeometrySegment(StaticMapRequest request)
    {
        if (request.Center.HasValue == request.Bounds.HasValue)
        {
            throw new ArgumentException(
                "StaticMapRequest must specify exactly one of Center or Bounds.",
                nameof(request));
        }

        return request.Center is { } center
            ? FormatCenter(center)
            : FormatBounds(request.Bounds!.Value);
    }

    private static string FormatCenter(StaticMapCenter center)
    {
        ValidateLonLat(center.Longitude, center.Latitude, nameof(StaticMapRequest.Center));
        if (center.Zoom is < MinZoom or > MaxZoom)
        {
            throw new ArgumentOutOfRangeException(
                nameof(center),
                center.Zoom,
                $"Zoom must be between {MinZoom} and {MaxZoom}.");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{center.Longitude},{center.Latitude},{center.Zoom}");
    }

    private static string FormatBounds(StaticMapBounds bounds)
    {
        ValidateLonLat(bounds.MinLongitude, bounds.MinLatitude, nameof(StaticMapRequest.Bounds));
        ValidateLonLat(bounds.MaxLongitude, bounds.MaxLatitude, nameof(StaticMapRequest.Bounds));
        if (bounds.MinLatitude >= bounds.MaxLatitude)
        {
            throw new ArgumentException("Bounds MinLatitude must be strictly less than MaxLatitude.", nameof(bounds));
        }

        if (bounds.MinLongitude.CompareTo(bounds.MaxLongitude) == 0)
        {
            throw new ArgumentException("Bounds MinLongitude and MaxLongitude must not be equal.", nameof(bounds));
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"bbox/{bounds.MinLongitude},{bounds.MinLatitude},{bounds.MaxLongitude},{bounds.MaxLatitude}");
    }

    private static void ValidateDimensionsAndDpi(StaticMapRequest request)
    {
        if (request.Width is < MinDimension or > MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                request.Width,
                $"Width must be between {MinDimension} and {MaxDimension}.");
        }

        if (request.Height is < MinDimension or > MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                request.Height,
                $"Height must be between {MinDimension} and {MaxDimension}.");
        }

        if (request.Dpi is { } dpi && dpi is not (72 or 150 or 300))
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                dpi,
                "DPI must be 72, 150, or 300.");
        }

        var effectiveDpi = request.Dpi ?? DefaultDpi;
        var scale = effectiveDpi / (double)DefaultDpi;
        var renderWidth = (long)Math.Round(request.Width * scale);
        var renderHeight = (long)Math.Round(request.Height * scale);
        if (renderWidth * renderHeight > MaxRenderPixels)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                $"Effective render size {renderWidth}x{renderHeight} at {effectiveDpi} DPI exceeds the {MaxRenderPixels} pixel limit.");
        }
    }

    private static string BuildQueryString(StaticMapRequest request)
    {
        var pairs = new List<string>(5);
        if (request.Dpi is { } dpi)
        {
            pairs.Add($"dpi={dpi.ToString(CultureInfo.InvariantCulture)}");
        }

        if (FormatLayers(request.LayerIds) is { } layers)
        {
            pairs.Add($"layers={Uri.EscapeDataString(layers)}");
        }

        if (FormatMarkers(request.Markers) is { } markers)
        {
            pairs.Add($"markers={Uri.EscapeDataString(markers)}");
        }

        if (FormatPath(request.Path) is { } path)
        {
            pairs.Add($"path={Uri.EscapeDataString(path)}");
        }

        if (!string.IsNullOrWhiteSpace(request.Filter))
        {
            pairs.Add($"filter={Uri.EscapeDataString(request.Filter)}");
        }

        return string.Join('&', pairs);
    }

    private static string? FormatLayers(IReadOnlyList<int>? layerIds)
    {
        if (layerIds is null || layerIds.Count == 0)
        {
            return null;
        }

        var sb = new StringBuilder();
        for (var i = 0; i < layerIds.Count; i++)
        {
            if (layerIds[i] < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(layerIds), layerIds[i], "Layer id must be non-negative.");
            }

            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(layerIds[i].ToString(CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    private static string? FormatMarkers(IReadOnlyList<StaticMapMarker>? markers)
    {
        if (markers is null || markers.Count == 0)
        {
            return null;
        }

        if (markers.Count > MaxMarkers)
        {
            throw new ArgumentOutOfRangeException(
                nameof(markers),
                markers.Count,
                $"At most {MaxMarkers} markers are supported.");
        }

        var segments = new string[markers.Count];
        for (var i = 0; i < markers.Count; i++)
        {
            segments[i] = FormatSingleMarker(markers[i]);
        }

        return string.Join('|', segments);
    }

    private static string FormatSingleMarker(StaticMapMarker marker)
    {
        ValidateLonLat(marker.Longitude, marker.Latitude, nameof(StaticMapRequest.Markers));
        if (string.IsNullOrWhiteSpace(marker.Color))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{marker.Longitude},{marker.Latitude}");
        }

        var color = marker.Color.Trim();
        if (color.Contains(',', StringComparison.Ordinal) || color.Contains('|', StringComparison.Ordinal))
        {
            throw new ArgumentException("Marker color must not contain ',' or '|'.", nameof(marker));
        }

        return string.Create(CultureInfo.InvariantCulture, $"{marker.Longitude},{marker.Latitude},{color}");
    }

    private static string? FormatPath(StaticMapPath? path)
    {
        if (path is null)
        {
            return null;
        }

        var vertices = path.Vertices ?? throw new ArgumentException("Path vertices are required.", nameof(path));
        if (vertices.Count is < MinPathVertices or > MaxPathVertices)
        {
            throw new ArgumentOutOfRangeException(
                nameof(path),
                vertices.Count,
                $"Path must contain between {MinPathVertices} and {MaxPathVertices} vertices.");
        }

        var segments = new List<string>(vertices.Count + 1);
        if (FormatPathStyle(path) is { } style)
        {
            segments.Add(style);
        }

        for (var i = 0; i < vertices.Count; i++)
        {
            ValidateLonLat(vertices[i].Longitude, vertices[i].Latitude, nameof(StaticMapPath.Vertices));
            segments.Add(string.Create(CultureInfo.InvariantCulture, $"{vertices[i].Longitude},{vertices[i].Latitude}"));
        }

        return string.Join('|', segments);
    }

    private static string? FormatPathStyle(StaticMapPath path)
    {
        var hasColor = !string.IsNullOrWhiteSpace(path.Color);
        var hasWidth = path.StrokeWidth.HasValue;
        if (!hasColor && !hasWidth)
        {
            return null;
        }

        var color = hasColor ? path.Color!.Trim() : DefaultPathColor;
        if (color.Contains(':', StringComparison.Ordinal) || color.Contains('|', StringComparison.Ordinal))
        {
            throw new ArgumentException("Path color must not contain ':' or '|'.", nameof(path));
        }

        var width = path.StrokeWidth ?? DefaultPathStrokeWidth;
        if (!float.IsFinite(width) || width <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(path), width, "Path stroke width must be finite and positive.");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{color}:{width}");
    }

    private static void ValidateLonLat(double lon, double lat, string paramName)
    {
        if (!double.IsFinite(lon) || lon is < MinLongitude or > MaxLongitude)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                lon,
                $"Longitude must be finite and between {MinLongitude} and {MaxLongitude}.");
        }

        if (!double.IsFinite(lat) || lat is < MinLatitude or > MaxLatitude)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                lat,
                $"Latitude must be finite and between {MinLatitude} and {MaxLatitude}.");
        }
    }

    private static string FormatToWire(StaticMapFormat format) => format switch
    {
        StaticMapFormat.Png => "png",
        StaticMapFormat.Jpeg => "jpeg",
        StaticMapFormat.Webp => "webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported static map format."),
    };
}
