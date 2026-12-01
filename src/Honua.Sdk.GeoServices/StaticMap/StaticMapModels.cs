// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.StaticMap;

/// <summary>Output image formats supported by the Honua StaticMap service.</summary>
public enum StaticMapFormat
{
    /// <summary>Portable Network Graphics (<c>png</c>).</summary>
    Png,

    /// <summary>JPEG image (<c>jpeg</c>).</summary>
    Jpeg,

    /// <summary>WebP image (<c>webp</c>).</summary>
    Webp,
}

/// <summary>Center point and zoom level in WGS84 degrees for a static map request.</summary>
public readonly record struct StaticMapCenter(double Longitude, double Latitude, int Zoom);

/// <summary>Geographic bounding box in WGS84 degrees for a static map request.</summary>
public readonly record struct StaticMapBounds(
    double MinLongitude,
    double MinLatitude,
    double MaxLongitude,
    double MaxLatitude);

/// <summary>Point marker overlay rendered on a static map image.</summary>
public readonly record struct StaticMapMarker(double Longitude, double Latitude, string? Color = null);

/// <summary>Geographic vertex coordinate in WGS84 degrees for a static map path overlay.</summary>
public readonly record struct StaticMapCoordinate(double Longitude, double Latitude);

/// <summary>Polyline path overlay rendered on a static map image.</summary>
public sealed record StaticMapPath
{
    /// <summary>Ordered geographic vertices forming the path (minimum 2, maximum 500).</summary>
    public required IReadOnlyList<StaticMapCoordinate> Vertices { get; init; }

    /// <summary>Optional stroke color string (hex or named color, e.g. <c>#FF0000</c>).</summary>
    public string? Color { get; init; }

    /// <summary>Optional stroke width in logical pixels (defaults to <c>2</c> on the server).</summary>
    public float? StrokeWidth { get; init; }
}

/// <summary>Typed parameters for rendering a static map image by center+zoom or bounding box.</summary>
public sealed record StaticMapRequest
{
    /// <summary>Default image width in logical pixels.</summary>
    public const int DefaultWidth = 600;

    /// <summary>Default image height in logical pixels.</summary>
    public const int DefaultHeight = 400;

    /// <summary>Target MapServer service identifier.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Center longitude, latitude, and zoom level (mutually exclusive with <see cref="Bounds"/>).</summary>
    public StaticMapCenter? Center { get; init; }

    /// <summary>Geographic bounding box (mutually exclusive with <see cref="Center"/>).</summary>
    public StaticMapBounds? Bounds { get; init; }

    /// <summary>Requested image width in logical pixels (1 to 4096).</summary>
    public int Width { get; init; } = DefaultWidth;

    /// <summary>Requested image height in logical pixels (1 to 4096).</summary>
    public int Height { get; init; } = DefaultHeight;

    /// <summary>Output image encoding format.</summary>
    public StaticMapFormat Format { get; init; } = StaticMapFormat.Png;

    /// <summary>Optional output DPI (<c>72</c>, <c>150</c>, or <c>300</c>; server defaults to <c>72</c>).</summary>
    public int? Dpi { get; init; }

    /// <summary>Optional list of public layer indices to render instead of default-visible layers.</summary>
    public IReadOnlyList<int>? LayerIds { get; init; }

    /// <summary>Optional point markers drawn over the map (up to 10 on Community, 100 on Pro).</summary>
    public IReadOnlyList<StaticMapMarker>? Markers { get; init; }

    /// <summary>Optional polyline overlay drawn over the map (2 to 20 vertices on Community, 500 on Pro).</summary>
    public StaticMapPath? Path { get; init; }

    /// <summary>Optional CQL2-Text attribute filter applied to rendered layers.</summary>
    public string? Filter { get; init; }

    /// <summary>Optional ETag sent in the <c>If-None-Match</c> header for conditional 304 responses.</summary>
    public string? IfNoneMatch { get; init; }

    /// <summary>Optional per-request image byte cap overriding the client default ceiling.</summary>
    public long? MaxResponseBytes { get; init; }
}

/// <summary>Bounded static map image response owned and disposed by the caller.</summary>
public sealed class StaticMapImageResult : IDisposable, IAsyncDisposable
{
    private readonly MemoryStream? _buffer;
    private bool _disposed;

    internal StaticMapImageResult(MemoryStream buffer, string? contentType, string? eTag)
    {
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
        ContentType = contentType;
        ContentLength = buffer.Length;
        ETag = eTag;
    }

    private StaticMapImageResult(string? eTag)
    {
        IsNotModified = true;
        ETag = eTag;
    }

    internal static StaticMapImageResult NotModified(string? eTag) => new(eTag);

    /// <summary>Readable image stream positioned at zero, or an empty stream when <see cref="IsNotModified"/> is true.</summary>
    public Stream Content
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer ?? Stream.Null;
        }
    }

    /// <summary>Buffered image bytes, or empty when <see cref="IsNotModified"/> is true.</summary>
    public ReadOnlyMemory<byte> Bytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_buffer is null)
            {
                return ReadOnlyMemory<byte>.Empty;
            }

            return _buffer.TryGetBuffer(out var segment)
                ? segment.AsMemory()
                : _buffer.ToArray();
        }
    }

    /// <summary>Response media type (for example <c>image/png</c>), or null on <c>304 Not Modified</c>.</summary>
    public string? ContentType { get; }

    /// <summary>Buffered image length in bytes (zero on <c>304 Not Modified</c>).</summary>
    public long ContentLength { get; }

    /// <summary>Entity tag returned in the response <c>ETag</c> header, when present.</summary>
    public string? ETag { get; }

    /// <summary>Whether the server returned <c>304 Not Modified</c> for the supplied <c>If-None-Match</c> tag.</summary>
    public bool IsNotModified { get; }

    /// <summary>Releases the underlying buffered image stream.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffer?.Dispose();
    }

    /// <summary>Asynchronously releases the underlying buffered image stream.</summary>
    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        return _buffer is null ? ValueTask.CompletedTask : _buffer.DisposeAsync();
    }
}
