// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Coverages.Terrain;

/// <summary>TileJSON 3.0 metadata and Honua extensions returned by <c>GET /terrain/{datasetId}/tile.json</c>.</summary>
public sealed class TerrainMetadataResponse
{
    /// <summary>TileJSON specification version.</summary>
    [JsonPropertyName("tilejson")]
    public string TileJson { get; init; } = string.Empty;

    /// <summary>Dataset display name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Optional dataset description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Optional dataset attribution text.</summary>
    [JsonPropertyName("attribution")]
    public string? Attribution { get; init; }

    /// <summary>Tile addressing scheme (typically <c>xyz</c>).</summary>
    [JsonPropertyName("scheme")]
    public string Scheme { get; init; } = string.Empty;

    /// <summary>Terrain-RGB tile URI templates.</summary>
    [JsonPropertyName("tiles")]
    public IReadOnlyList<string> Tiles { get; init; } = [];

    /// <summary>Minimum supported zoom level.</summary>
    [JsonPropertyName("minzoom")]
    public int MinZoom { get; init; }

    /// <summary>Maximum supported zoom level.</summary>
    [JsonPropertyName("maxzoom")]
    public int MaxZoom { get; init; }

    /// <summary>WGS84 bounding box <c>[west, south, east, north]</c>.</summary>
    [JsonPropertyName("bounds")]
    public IReadOnlyList<double>? Bounds { get; init; }

    /// <summary>Default map center <c>[lon, lat, zoom]</c>.</summary>
    [JsonPropertyName("center")]
    public IReadOnlyList<double>? Center { get; init; }

    /// <summary>Terrain encoding format (typically <c>terrain-rgb</c>).</summary>
    [JsonPropertyName("format")]
    public string Format { get; init; } = string.Empty;

    /// <summary>Elevation encoding metadata.</summary>
    [JsonPropertyName("encoding")]
    public TerrainEncodingMetadata Encoding { get; init; } = new();

    /// <summary>Underlying raster dataset source metadata.</summary>
    [JsonPropertyName("source")]
    public TerrainSourceMetadata Source { get; init; } = new();

    /// <summary>No-data pixel encoding semantics.</summary>
    [JsonPropertyName("noData")]
    public TerrainNoDataMetadata NoData { get; init; } = new();

    /// <summary>Dataset coverage bounds and zoom limits.</summary>
    [JsonPropertyName("coverage")]
    public TerrainCoverageMetadata Coverage { get; init; } = new();

    /// <summary>Availability of Terrain-RGB and Quantized-Mesh formats.</summary>
    [JsonPropertyName("capabilities")]
    public TerrainCapabilitiesMetadata Capabilities { get; init; } = new();

    /// <summary>Hypermedia links across terrain formats.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<TerrainLinkMetadata> Links { get; init; } = [];

    /// <summary>Whether terrain tile serving is supported for this dataset.</summary>
    [JsonPropertyName("supported")]
    public bool Supported { get; init; }

    /// <summary>Diagnostic reasons when <see cref="Supported"/> is <c>false</c>.</summary>
    [JsonPropertyName("unsupportedReasons")]
    public IReadOnlyList<string> UnsupportedReasons { get; init; } = [];
}

/// <summary>Terrain-RGB pixel encoding formula metadata.</summary>
public sealed class TerrainEncodingMetadata
{
    /// <summary>Encoding type identifier (typically <c>mapbox-terrain-rgb</c>).</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Human-readable elevation decoding formula.</summary>
    [JsonPropertyName("formula")]
    public string Formula { get; init; } = string.Empty;

    /// <summary>Elevation units (typically <c>meters</c>).</summary>
    [JsonPropertyName("units")]
    public string Units { get; init; } = string.Empty;

    /// <summary>Square tile dimension in pixels.</summary>
    [JsonPropertyName("tileSize")]
    public int TileSize { get; init; }
}

/// <summary>Underlying raster source metadata for a terrain dataset.</summary>
public sealed class TerrainSourceMetadata
{
    /// <summary>Terrain dataset identifier.</summary>
    [JsonPropertyName("datasetId")]
    public string DatasetId { get; init; } = string.Empty;

    /// <summary>Underlying storage layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Raster identifiers contributing to the terrain mosaic.</summary>
    [JsonPropertyName("rasterIds")]
    public IReadOnlyList<long> RasterIds { get; init; } = [];

    /// <summary>Total contributing raster count.</summary>
    [JsonPropertyName("rasterCount")]
    public int RasterCount { get; init; }

    /// <summary>Source coordinate reference system string, if known.</summary>
    [JsonPropertyName("sourceCrs")]
    public string? SourceCrs { get; init; }

    /// <summary>Source SRID, if known.</summary>
    [JsonPropertyName("sourceSrid")]
    public int? SourceSrid { get; init; }

    /// <summary>Source spatial extent, if known.</summary>
    [JsonPropertyName("sourceExtent")]
    public TerrainExtentMetadata? SourceExtent { get; init; }

    /// <summary>Source raster pixel data type.</summary>
    [JsonPropertyName("pixelType")]
    public string? PixelType { get; init; }

    /// <summary>Source raster band count.</summary>
    [JsonPropertyName("bandCount")]
    public int? BandCount { get; init; }

    /// <summary>Declared vertical unit, if present.</summary>
    [JsonPropertyName("verticalUnit")]
    public string? VerticalUnit { get; init; }

    /// <summary>Declared vertical datum, if present.</summary>
    [JsonPropertyName("verticalDatum")]
    public string? VerticalDatum { get; init; }

    /// <summary>Default vertical unit assumption when undeclared.</summary>
    [JsonPropertyName("verticalUnitAssumption")]
    public string VerticalUnitAssumption { get; init; } = string.Empty;
}

/// <summary>Bounding extent of a terrain dataset in source coordinates.</summary>
public sealed class TerrainExtentMetadata
{
    /// <summary>Minimum X coordinate.</summary>
    [JsonPropertyName("xmin")]
    public double XMin { get; init; }

    /// <summary>Minimum Y coordinate.</summary>
    [JsonPropertyName("ymin")]
    public double YMin { get; init; }

    /// <summary>Maximum X coordinate.</summary>
    [JsonPropertyName("xmax")]
    public double XMax { get; init; }

    /// <summary>Maximum Y coordinate.</summary>
    [JsonPropertyName("ymax")]
    public double YMax { get; init; }

    /// <summary>Optional SRID of the extent.</summary>
    [JsonPropertyName("srid")]
    public int? Srid { get; init; }
}

/// <summary>No-data encoding semantics for Terrain-RGB tiles.</summary>
public sealed class TerrainNoDataMetadata
{
    /// <summary>Original source raster no-data value, if known.</summary>
    [JsonPropertyName("sourceNoDataValue")]
    public double? SourceNoDataValue { get; init; }

    /// <summary>Sentinel elevation value in meters representing no-data.</summary>
    [JsonPropertyName("terrainRgbSentinelMeters")]
    public double TerrainRgbSentinelMeters { get; init; }

    /// <summary>RGB triplet used to encode no-data pixels.</summary>
    [JsonPropertyName("terrainRgbSentinel")]
    public IReadOnlyList<int> TerrainRgbSentinel { get; init; } = [];

    /// <summary>Human-readable no-data semantics description.</summary>
    [JsonPropertyName("semantics")]
    public string Semantics { get; init; } = string.Empty;
}

/// <summary>Coverage bounds and zoom range for a terrain dataset.</summary>
public sealed class TerrainCoverageMetadata
{
    /// <summary>WGS84 bounding box <c>[west, south, east, north]</c>.</summary>
    [JsonPropertyName("wgs84Bounds")]
    public IReadOnlyList<double>? Wgs84Bounds { get; init; }

    /// <summary>Minimum supported zoom level.</summary>
    [JsonPropertyName("minZoom")]
    public int MinZoom { get; init; }

    /// <summary>Maximum supported zoom level.</summary>
    [JsonPropertyName("maxZoom")]
    public int MaxZoom { get; init; }

    /// <summary>Contributing raster count.</summary>
    [JsonPropertyName("rasterCount")]
    public int RasterCount { get; init; }

    /// <summary>Whether the dataset currently has spatial coverage.</summary>
    [JsonPropertyName("hasCoverage")]
    public bool HasCoverage { get; init; }
}

/// <summary>Availability of Terrain-RGB and Quantized-Mesh endpoints.</summary>
public sealed class TerrainCapabilitiesMetadata
{
    /// <summary>Terrain-RGB capability status.</summary>
    [JsonPropertyName("terrainRgb")]
    public TerrainCapabilityStatus TerrainRgb { get; init; } = new();

    /// <summary>Quantized-Mesh capability status.</summary>
    [JsonPropertyName("quantizedMesh")]
    public TerrainCapabilityStatus QuantizedMesh { get; init; } = new();
}

/// <summary>Availability status for a single terrain serving format.</summary>
public sealed class TerrainCapabilityStatus
{
    /// <summary>Server capability key.</summary>
    [JsonPropertyName("capability")]
    public string Capability { get; init; } = string.Empty;

    /// <summary>Terrain format identifier.</summary>
    [JsonPropertyName("format")]
    public string Format { get; init; } = string.Empty;

    /// <summary>Whether the format is currently available.</summary>
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    /// <summary>Status token (such as <c>available</c> or <c>unsupported</c>).</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Metadata endpoint URL for this format, if available.</summary>
    [JsonPropertyName("href")]
    public string? Href { get; init; }

    /// <summary>Reasons explaining unavailability, if any.</summary>
    [JsonPropertyName("reasons")]
    public IReadOnlyList<string> Reasons { get; init; } = [];
}

/// <summary>Hypermedia link referencing a terrain metadata document.</summary>
public sealed class TerrainLinkMetadata
{
    /// <summary>Link relation type.</summary>
    [JsonPropertyName("rel")]
    public string Rel { get; init; } = string.Empty;

    /// <summary>Target URL.</summary>
    [JsonPropertyName("href")]
    public string Href { get; init; } = string.Empty;

    /// <summary>Media type of the linked document.</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Terrain format identifier.</summary>
    [JsonPropertyName("format")]
    public string Format { get; init; } = string.Empty;

    /// <summary>Human-readable link title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;
}

/// <summary>Coordinates for a Terrain-RGB XYZ PNG tile request.</summary>
public readonly record struct TerrainTileRequest(int Z, int X, int Y);

/// <summary>Binary terrain tile payload returned by Terrain-RGB or Quantized-Mesh endpoints.</summary>
public sealed class TerrainTileResponse
{
    /// <summary>Raw tile bytes returned by the server.</summary>
    public ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>HTTP content type header value.</summary>
    public string? ContentType { get; init; }

    /// <summary>HTTP content encoding header value (for example <c>gzip</c>).</summary>
    public string? ContentEncoding { get; init; }

    /// <summary>Entity tag returned by the server, if present.</summary>
    public string? ETag { get; init; }

    /// <summary>Whether the payload is gzip-compressed.</summary>
    public bool IsGzipEncoded =>
        string.Equals(ContentEncoding, "gzip", StringComparison.OrdinalIgnoreCase)
        || (Bytes.Length >= 2 && Bytes.Span[0] == 0x1F && Bytes.Span[1] == 0x8B);
}
