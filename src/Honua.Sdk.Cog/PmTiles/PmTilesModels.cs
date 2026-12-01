// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Honua.Sdk.Cog.PmTiles;

/// <summary>Compression algorithms defined by the PMTiles v3 specification.</summary>
public enum PmTilesCompression
{
    /// <summary>Unknown or unspecified compression.</summary>
    Unknown = 0,

    /// <summary>No compression.</summary>
    None = 1,

    /// <summary>Gzip compression.</summary>
    Gzip = 2,

    /// <summary>Brotli compression.</summary>
    Brotli = 3,

    /// <summary>Zstandard compression.</summary>
    Zstd = 4,
}

/// <summary>Tile payload types defined by the PMTiles v3 specification.</summary>
public enum PmTilesTileType
{
    /// <summary>Unknown or custom tile payload type.</summary>
    Unknown = 0,

    /// <summary>Mapbox Vector Tile (MVT) protobuf payload.</summary>
    Mvt = 1,

    /// <summary>PNG raster tile.</summary>
    Png = 2,

    /// <summary>JPEG raster tile.</summary>
    Jpeg = 3,

    /// <summary>WebP raster tile.</summary>
    Webp = 4,

    /// <summary>AVIF raster tile.</summary>
    Avif = 5,
}

/// <summary>Parsed 127-byte PMTiles v3 archive header.</summary>
public sealed record PmTilesHeader
{
    /// <summary>PMTiles specification version (3).</summary>
    public byte SpecVersion { get; init; }

    /// <summary>Byte offset of the root directory within the archive.</summary>
    public ulong RootDirectoryOffset { get; init; }

    /// <summary>Byte length of the root directory.</summary>
    public ulong RootDirectoryLength { get; init; }

    /// <summary>Byte offset of the JSON metadata section.</summary>
    public ulong JsonMetadataOffset { get; init; }

    /// <summary>Byte length of the JSON metadata section.</summary>
    public ulong JsonMetadataLength { get; init; }

    /// <summary>Byte offset of the leaf directories section.</summary>
    public ulong LeafDirectoryOffset { get; init; }

    /// <summary>Byte length of the leaf directories section.</summary>
    public ulong LeafDirectoryLength { get; init; }

    /// <summary>Byte offset of the tile data section.</summary>
    public ulong TileDataOffset { get; init; }

    /// <summary>Byte length of the tile data section.</summary>
    public ulong TileDataLength { get; init; }

    /// <summary>Total addressed tiles in the archive.</summary>
    public ulong AddressedTilesCount { get; init; }

    /// <summary>Total directory tile entries in the archive.</summary>
    public ulong TileEntriesCount { get; init; }

    /// <summary>Total deduplicated tile content blobs in the archive.</summary>
    public ulong TileContentsCount { get; init; }

    /// <summary>Whether tile contents are stored in clustered Hilbert order.</summary>
    public bool Clustered { get; init; }

    /// <summary>Compression applied to directories and JSON metadata.</summary>
    public PmTilesCompression InternalCompression { get; init; }

    /// <summary>Compression applied to individual tile payloads.</summary>
    public PmTilesCompression TileCompression { get; init; }

    /// <summary>Payload format of tiles stored in the archive.</summary>
    public PmTilesTileType TileType { get; init; }

    /// <summary>Minimum zoom level present in the archive.</summary>
    public byte MinZoom { get; init; }

    /// <summary>Maximum zoom level present in the archive.</summary>
    public byte MaxZoom { get; init; }

    /// <summary>Minimum longitude in WGS84 degrees.</summary>
    public double MinLongitude { get; init; }

    /// <summary>Minimum latitude in WGS84 degrees.</summary>
    public double MinLatitude { get; init; }

    /// <summary>Maximum longitude in WGS84 degrees.</summary>
    public double MaxLongitude { get; init; }

    /// <summary>Maximum latitude in WGS84 degrees.</summary>
    public double MaxLatitude { get; init; }

    /// <summary>Suggested initial center zoom level.</summary>
    public byte CenterZoom { get; init; }

    /// <summary>Suggested initial center longitude in WGS84 degrees.</summary>
    public double CenterLongitude { get; init; }

    /// <summary>Suggested initial center latitude in WGS84 degrees.</summary>
    public double CenterLatitude { get; init; }
}

/// <summary>Tile coordinates and read options for a PMTiles lookup.</summary>
public sealed record PmTilesTileRequest
{
    /// <summary>Tile zoom level (0..26).</summary>
    public required int Z { get; init; }

    /// <summary>Tile column index (0..2^Z - 1).</summary>
    public required int X { get; init; }

    /// <summary>Tile row index (0..2^Z - 1).</summary>
    public required int Y { get; init; }

    /// <summary>Whether to decompress gzip/brotli tile payloads when supported (defaults to <c>true</c>).</summary>
    public bool Decompress { get; init; } = true;
}

/// <summary>A single tile retrieved from a PMTiles v3 archive.</summary>
public sealed record PmTilesTileResponse
{
    /// <summary>Tile payload bytes.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches SDK binary payload conventions across Cog and OgcTiles.")]
    public required byte[] Data { get; init; }

    /// <summary>Tile payload format declared in the archive header.</summary>
    public required PmTilesTileType TileType { get; init; }

    /// <summary>Tile compression declared in the archive header.</summary>
    public required PmTilesCompression Compression { get; init; }

    /// <summary>Whether <see cref="Data"/> has been decompressed by the client.</summary>
    public required bool IsDecompressed { get; init; }

    /// <summary>MIME media type corresponding to <see cref="TileType"/>.</summary>
    public required string ContentType { get; init; }

    /// <summary>Tile zoom level.</summary>
    public required int Z { get; init; }

    /// <summary>Tile column index.</summary>
    public required int X { get; init; }

    /// <summary>Tile row index.</summary>
    public required int Y { get; init; }
}

internal readonly record struct PmTilesDirectoryEntry(
    ulong TileId,
    ulong Offset,
    uint Length,
    uint RunLength);
