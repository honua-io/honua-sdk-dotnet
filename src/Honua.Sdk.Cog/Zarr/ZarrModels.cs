// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Honua.Sdk.Cog.Zarr;

/// <summary>Zarr specification format version.</summary>
public enum ZarrFormatVersion
{
    /// <summary>Unspecified Zarr format version.</summary>
    Unknown = 0,

    /// <summary>Zarr v2 format (<c>.zarray</c>, <c>.zattrs</c>, <c>.zgroup</c>).</summary>
    V2 = 2,

    /// <summary>Zarr v3 format (<c>zarr.json</c>).</summary>
    V3 = 3,
}

/// <summary>Node kind described by Zarr metadata.</summary>
public enum ZarrNodeType
{
    /// <summary>An N-dimensional chunked Zarr array.</summary>
    Array = 0,

    /// <summary>A hierarchical Zarr group.</summary>
    Group = 1,
}

/// <summary>Parsed Zarr v2 or v3 array or group metadata.</summary>
public sealed record ZarrArrayMetadata
{
    /// <summary>Detected Zarr specification version (2 or 3).</summary>
    public required ZarrFormatVersion Format { get; init; }

    /// <summary>Node kind (array or group).</summary>
    public required ZarrNodeType NodeType { get; init; }

    /// <summary>Array shape dimensions (empty for groups or scalar arrays).</summary>
    public IReadOnlyList<long> Shape { get; init; } = [];

    /// <summary>Chunk shape dimensions (empty for groups or scalar arrays).</summary>
    public IReadOnlyList<int> Chunks { get; init; } = [];

    /// <summary>Element data type identifier (NumPy dtype for v2 or Zarr v3 data_type string).</summary>
    public string? DataType { get; init; }

    /// <summary>Memory layout order (<c>C</c> or <c>F</c>), when declared.</summary>
    public string? Order { get; init; }

    /// <summary>Chunk key coordinate separator (<c>.</c> or <c>/</c>).</summary>
    public string DimensionSeparator { get; init; } = ".";

    /// <summary>Chunk key prefix (<c>c</c> for Zarr v3 default encoding, empty for v2).</summary>
    public string ChunkKeyPrefix { get; init; } = string.Empty;

    /// <summary>Primary compressor identifier (for example <c>gzip</c>, <c>zlib</c>, <c>blosc</c>, <c>zstd</c>), when declared.</summary>
    public string? Compressor { get; init; }

    /// <summary>Ordered Zarr v3 codec names (or v2 filter/compressor ids).</summary>
    public IReadOnlyList<string> Codecs { get; init; } = [];

    /// <summary>Array fill value JSON token, when present.</summary>
    public JsonElement? FillValue { get; init; }

    /// <summary>Dimension names in axis order with null for an unnamed axis, or an empty list when none are declared.</summary>
    public IReadOnlyList<string?> DimensionNames { get; init; } = [];

    /// <summary>Inline attributes embedded in Zarr v3 <c>zarr.json</c>, when present.</summary>
    public JsonElement? Attributes { get; init; }

    /// <summary>Raw metadata JSON element as received from the store.</summary>
    public JsonElement RawMetadata { get; init; }
}

/// <summary>Parameters for reading a single Zarr array chunk.</summary>
public sealed record ZarrChunkRequest
{
    /// <summary>Zero-based chunk grid coordinates (one index per array dimension).</summary>
    public required IReadOnlyList<int> ChunkCoordinates { get; init; }

    /// <summary>Optional array path relative to the Zarr store root.</summary>
    public string? ArrayPath { get; init; }

    /// <summary>Optional pre-fetched metadata to avoid an extra metadata round-trip.</summary>
    public ZarrArrayMetadata? Metadata { get; init; }

    /// <summary>Whether to decompress gzip/zlib chunk payloads automatically (defaults to <c>true</c>).</summary>
    public bool Decompress { get; init; } = true;
}

/// <summary>A single chunk retrieved from a Zarr v2 or v3 store.</summary>
public sealed record ZarrChunkResponse
{
    /// <summary>Chunk payload bytes.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches SDK binary payload conventions across Cog and OgcTiles.")]
    public required byte[] Data { get; init; }

    /// <summary>Resolved chunk key relative to the array root (for example <c>0.0</c> or <c>c/0/0</c>).</summary>
    public required string ChunkKey { get; init; }

    /// <summary>Zero-based chunk grid coordinates requested.</summary>
    public required IReadOnlyList<int> ChunkCoordinates { get; init; }

    /// <summary>HTTP Content-Type returned by the store, when available.</summary>
    public string? ContentType { get; init; }

    /// <summary>Whether <see cref="Data"/> was decompressed by the client.</summary>
    public required bool IsDecompressed { get; init; }
}
