// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Internal;

namespace Honua.Sdk.Cog.Models;

/// <summary>Hard request, byte, and pixel bounds enforced on every direct COG Range session.</summary>
public sealed record HonuaCogTransferLimits
{
    /// <summary>Maximum HTTP Range requests permitted during metadata probing (default: 16).</summary>
    public int MaxMetadataRequests { get; init; } = 16;

    /// <summary>Maximum HTTP Range requests permitted across window tile reads (default: 64).</summary>
    public int MaxWindowRequests { get; init; } = 64;

    /// <summary>Maximum byte span for any single HTTP Range request (default: 4 MiB).</summary>
    public long MaxRangeBytes { get; init; } = 4L * 1024 * 1024;

    /// <summary>Maximum cumulative bytes fetched for header and IFD metadata (default: 1 MiB).</summary>
    public long MaxMetadataBytes { get; init; } = 1L * 1024 * 1024;

    /// <summary>Maximum cumulative bytes fetched for window tile payloads (default: 16 MiB).</summary>
    public long MaxWindowBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>Maximum cumulative bytes fetched across the entire session (default: 32 MiB).</summary>
    public long MaxTotalBytes { get; init; } = 32L * 1024 * 1024;

    /// <summary>Maximum output pixel count permitted for a single window read (default: 16,777,216).</summary>
    public long MaxWindowPixels { get; init; } = 16_777_216;

    /// <summary>Maximum combined decoded tile and output buffer bytes per window read (default: 64 MiB).</summary>
    public long MaxDecodedBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Initial header probe size in bytes (default: 16,384).</summary>
    public int InitialHeaderBytes { get; init; } = 16_384;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxMetadataRequests);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWindowRequests);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxRangeBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxMetadataBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWindowBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxTotalBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxWindowPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxDecodedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(InitialHeaderBytes);
    }
}

/// <summary>One recorded HTTP Range request issued by a COG session.</summary>
public sealed record CogRangeRecord
{
    /// <summary>1-based request sequence number within the session.</summary>
    public required int Sequence { get; init; }

    /// <summary>Logical purpose of the Range read (<c>metadata</c> or <c>window</c>).</summary>
    public required string Purpose { get; init; }

    /// <summary>Requested zero-based byte offset.</summary>
    public required long Offset { get; init; }

    /// <summary>Requested byte length.</summary>
    public required long Length { get; init; }

    /// <summary>Actual payload bytes received for this request.</summary>
    public required long BytesReceived { get; init; }

    /// <summary>Outcome classification (<c>success</c> or <c>rejected</c>).</summary>
    public required string Outcome { get; init; }

    /// <summary>HTTP status code returned by the server, when available.</summary>
    public int? StatusCode { get; init; }

    /// <summary>Server <c>Content-Range</c> header value, when present.</summary>
    public string? ContentRange { get; init; }

    /// <summary>Server validator (<c>ETag</c> or <c>Last-Modified</c>), when present.</summary>
    public string? Validator { get; init; }

    /// <summary>Machine-readable rejection code when <see cref="Outcome"/> is <c>rejected</c>.</summary>
    public string? ErrorCode { get; init; }
}

/// <summary>Deterministic Range-request evidence recorded across a COG session.</summary>
public sealed record CogTransferLedger
{
    /// <summary>Total Range requests attempted.</summary>
    public required int Requests { get; init; }

    /// <summary>Total bytes fetched across metadata and window reads.</summary>
    public required long BytesFetched { get; init; }

    /// <summary>Count of metadata Range requests completed.</summary>
    public required int MetadataRequests { get; init; }

    /// <summary>Bytes fetched during metadata probing.</summary>
    public required long MetadataBytes { get; init; }

    /// <summary>Count of window tile Range requests completed.</summary>
    public required int WindowRequests { get; init; }

    /// <summary>Bytes fetched during window tile reads.</summary>
    public required long WindowBytes { get; init; }

    /// <summary>Ordered log of individual Range requests.</summary>
    public required IReadOnlyList<CogRangeRecord> Ranges { get; init; }
}

/// <summary>One IFD resolution level inside a Cloud-Optimized GeoTIFF.</summary>
public sealed record CogOverviewLevel
{
    /// <summary>Zero-based IFD index (0 is full resolution).</summary>
    public required int Index { get; init; }

    /// <summary>Raster width in pixels at this level.</summary>
    public required int Width { get; init; }

    /// <summary>Raster height in pixels at this level.</summary>
    public required int Height { get; init; }

    /// <summary>Internal tile width in pixels.</summary>
    public required int TileWidth { get; init; }

    /// <summary>Internal tile height in pixels.</summary>
    public required int TileHeight { get; init; }

    /// <summary>Byte offsets for each internal tile in row-major order.</summary>
    public required IReadOnlyList<long> TileOffsets { get; init; }

    /// <summary>Compressed byte counts for each internal tile in row-major order.</summary>
    public required IReadOnlyList<long> TileByteCounts { get; init; }

    internal CogMaskLevel? Mask { get; init; }

    internal bool TryGetPixel((double Column, double Row) position, out (int Column, int Row) pixel)
    {
        var isInside = position.Column >= 0 && position.Column < Width && position.Row >= 0 && position.Row < Height;
        pixel = isInside ? ((int)position.Column, (int)position.Row) : default;
        return isInside;
    }
}

/// <summary>Spatial bounding box of a GeoTIFF or COG window read.</summary>
public sealed record CogBounds
{
    /// <summary>Minimum X coordinate.</summary>
    public required double MinX { get; init; }

    /// <summary>Minimum Y coordinate.</summary>
    public required double MinY { get; init; }

    /// <summary>Maximum X coordinate.</summary>
    public required double MaxX { get; init; }

    /// <summary>Maximum Y coordinate.</summary>
    public required double MaxY { get; init; }
}

/// <summary>Six-parameter affine geotransform mapping pixel coordinates to spatial coordinates.</summary>
public sealed record CogGeoTransform
{
    /// <summary>Origin X coordinate of the upper-left corner.</summary>
    public required double OriginX { get; init; }

    /// <summary>Pixel width (X scale).</summary>
    public required double PixelWidth { get; init; }

    /// <summary>Row rotation term.</summary>
    public required double RotationX { get; init; }

    /// <summary>Origin Y coordinate of the upper-left corner.</summary>
    public required double OriginY { get; init; }

    /// <summary>Column rotation term.</summary>
    public required double RotationY { get; init; }

    /// <summary>Pixel height (typically negative for north-up rasters).</summary>
    public required double PixelHeight { get; init; }
}

/// <summary>GeoTIFF/COG structural and georeferencing metadata extracted via bounded Range probes.</summary>
public sealed record CogMetadata
{
    /// <summary>Full-resolution raster width in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>Full-resolution raster height in pixels.</summary>
    public required int Height { get; init; }

    /// <summary>Internal tile width in pixels.</summary>
    public required int TileWidth { get; init; }

    /// <summary>Internal tile height in pixels.</summary>
    public required int TileHeight { get; init; }

    /// <summary>Number of samples per pixel (bands).</summary>
    public required int BandCount { get; init; }

    /// <summary>Bits per sample for each band.</summary>
    public required int BitsPerSample { get; init; }

    /// <summary>TIFF SampleFormat tag value (1=uint, 2=int, 3=float).</summary>
    public required int SampleFormat { get; init; }

    /// <summary>Normalized pixel data type name (for example <c>uint8</c> or <c>float32</c>).</summary>
    public required string PixelType { get; init; }

    /// <summary>Normalized TIFF compression name (for example <c>NONE</c>, <c>DEFLATE</c>, <c>LZW</c>).</summary>
    public required string Compression { get; init; }

    /// <summary>TIFF horizontal/floating-point predictor tag value.</summary>
    public required int Predictor { get; init; }

    /// <summary>TIFF PhotometricInterpretation tag value.</summary>
    public required int PhotometricInterpretation { get; init; }

    /// <summary>TIFF PlanarConfiguration tag value (1=chunky).</summary>
    public required int PlanarConfiguration { get; init; }

    /// <summary>EPSG code of the coordinate reference system, or null when the file declares none or defines a custom one.</summary>
    public int? Srid { get; init; }

    /// <summary>Whether the file defines its own coordinate reference system, which has no EPSG code.</summary>
    public bool HasCustomCrs { get; init; }

    /// <summary>Affine geotransform derived from GeoTIFF model tags, when present.</summary>
    public CogGeoTransform? GeoTransform { get; init; }

    /// <summary>Spatial bounding box computed from dimensions and geotransform, when present.</summary>
    public CogBounds? Bounds { get; init; }

    /// <summary>GDAL_NODATA tag string, when present.</summary>
    public string? NoData { get; init; }

    /// <summary>The full-resolution image and its internally tiled overviews, without transparency masks.</summary>
    public required IReadOnlyList<CogOverviewLevel> Overviews { get; init; }

    /// <summary>Pinned entity tag or validator observed during header probing.</summary>
    public string? ETag { get; init; }

    /// <summary>Total object size in bytes advertised by <c>Content-Range</c>, when known.</summary>
    public long? SizeBytes { get; init; }
}

/// <summary>Parameters for a managed COG tile request on <c>/api/v1/cloud-rasters/{id}/tiles/...</c>.</summary>
public sealed record CogTileRequest
{
    /// <summary>Tile zoom level (0..30).</summary>
    public required int Z { get; init; }

    /// <summary>Tile column index.</summary>
    public required int X { get; init; }

    /// <summary>Tile row index.</summary>
    public required int Y { get; init; }

    /// <summary>Tile matrix set identifier, defaulting to <c>WebMercatorQuad</c>.</summary>
    public string TileMatrixSet { get; init; } = "WebMercatorQuad";

    /// <summary>Requested tile format extension (<c>png</c>, <c>jpg</c>, <c>jpeg</c>, or <c>webp</c>).</summary>
    public string OutputFormat { get; init; } = "png";

    /// <summary>Requests server-side async promotion hint behavior when budgets are exceeded.</summary>
    public bool RequestAsyncPromotion { get; init; }

    /// <summary>Optional additional query parameters forwarded to the tile endpoint.</summary>
    public IReadOnlyDictionary<string, string?>? AdditionalParameters { get; init; }
}

/// <summary>Tile payload and metadata returned from Honua's managed COG tile route.</summary>
public sealed record CogTileResponse
{
    /// <summary>Raw encoded tile image bytes.</summary>
    public required ReadOnlyMemory<byte> Content { get; init; }

    /// <summary>HTTP media type of the returned tile.</summary>
    public required string ContentType { get; init; }

    /// <summary>Weak or strong entity tag returned by the server, when present.</summary>
    public string? ETag { get; init; }

    /// <summary>Registered cloud raster identifier.</summary>
    public required long CloudRasterId { get; init; }

    /// <summary>Tile matrix set identifier.</summary>
    public required string TileMatrixSet { get; init; }

    /// <summary>Tile zoom level.</summary>
    public required int Z { get; init; }

    /// <summary>Tile column index.</summary>
    public required int X { get; init; }

    /// <summary>Tile row index.</summary>
    public required int Y { get; init; }
}

/// <summary>Spatial extent and target pixel dimensions for a bounded COG window read.</summary>
public sealed record CogWindowRequest
{
    /// <summary>Target spatial bounding box in the COG's coordinate reference system.</summary>
    public required CogBounds Bounds { get; init; }

    /// <summary>Target output width in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>Target output height in pixels.</summary>
    public required int Height { get; init; }
}

/// <summary>Decoded band-major raster window and Range transfer evidence returned by <see cref="HonuaCogSession.ReadWindowAsync(CogWindowRequest, CancellationToken)"/>.</summary>
public sealed record CogWindowData
{
    /// <summary>Output width in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>Output height in pixels.</summary>
    public required int Height { get; init; }

    /// <summary>Number of bands in <see cref="RawSamples"/>.</summary>
    public required int BandCount { get; init; }

    /// <summary>Normalized pixel data type name.</summary>
    public required string PixelType { get; init; }

    /// <summary>Spatial bounds represented by the returned pixels.</summary>
    public required CogBounds Bounds { get; init; }

    /// <summary>CRS label such as <c>EPSG:3857</c>, or null when the file declares no CRS or a custom one.</summary>
    public string? Crs { get; init; }

    /// <summary>Decoded band-major raw sample bytes ordered as <c>(band, y, x)</c>; invalid samples hold the NoData value, or zero without one.</summary>
    public required ReadOnlyMemory<byte> RawSamples { get; init; }

    /// <summary>One byte per sample ordered as <c>(band, y, x)</c>: 1 when valid, 0 when outside the raster, missing, masked or NoData.</summary>
    public required ReadOnlyMemory<byte> ValidityMask { get; init; }

    /// <summary>Deterministic Range transfer ledger collected by the session.</summary>
    public required CogTransferLedger Transfer { get; init; }
}

/// <summary>Configuration options for opening a direct or managed <see cref="HonuaCogSession"/>.</summary>
public sealed record HonuaCogSessionOptions
{
    /// <summary>Optional caller-managed <see cref="HttpClient"/> used for direct Range requests.</summary>
    public HttpClient? HttpClient { get; init; }

    /// <summary>Time allowed for each Range request (default: 30 seconds). <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> leaves the limit to <see cref="HttpClient"/>.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Optional additional HTTP headers attached to direct Range requests.</summary>
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    /// <summary>Transfer request, byte, and pixel budgets enforced by the session.</summary>
    public HonuaCogTransferLimits Limits { get; init; } = new();

    /// <summary>Default tile matrix set identifier for managed tile requests.</summary>
    public string TileMatrixSet { get; init; } = "WebMercatorQuad";
}
