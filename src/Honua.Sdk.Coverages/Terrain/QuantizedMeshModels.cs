// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Coverages.Terrain;

/// <summary>Cesium <c>quantized-mesh-1.0</c> metadata returned by <c>GET /terrain/{datasetId}/layer.json</c>.</summary>
public sealed class QuantizedMeshLayerMetadataResponse
{
    /// <summary>TileJSON compatibility version.</summary>
    [JsonPropertyName("tilejson")]
    public string TileJson { get; init; } = string.Empty;

    /// <summary>Dataset display name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Optional dataset description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Optional attribution string.</summary>
    [JsonPropertyName("attribution")]
    public string? Attribution { get; init; }

    /// <summary>Layer metadata schema version.</summary>
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    /// <summary>Terrain format identifier (<c>quantized-mesh-1.0</c>).</summary>
    [JsonPropertyName("format")]
    public string Format { get; init; } = string.Empty;

    /// <summary>Tile addressing scheme (<c>tms</c>).</summary>
    [JsonPropertyName("scheme")]
    public string Scheme { get; init; } = string.Empty;

    /// <summary>Geographic projection identifier (<c>EPSG:4326</c>).</summary>
    [JsonPropertyName("projection")]
    public string Projection { get; init; } = string.Empty;

    /// <summary>WGS84 bounding box <c>[west, south, east, north]</c>.</summary>
    [JsonPropertyName("bounds")]
    public IReadOnlyList<double>? Bounds { get; init; }

    /// <summary>Minimum supported zoom level.</summary>
    [JsonPropertyName("minzoom")]
    public int MinZoom { get; init; }

    /// <summary>Maximum supported zoom level.</summary>
    [JsonPropertyName("maxzoom")]
    public int MaxZoom { get; init; }

    /// <summary>Quantized-mesh tile URI templates.</summary>
    [JsonPropertyName("tiles")]
    public IReadOnlyList<string> Tiles { get; init; } = [];

    /// <summary>Supported quantized-mesh binary extensions (for example <c>octvertexnormals</c>).</summary>
    [JsonPropertyName("extensions")]
    public IReadOnlyList<string> Extensions { get; init; } = [];

    /// <summary>Per-zoom available TMS tile ranges.</summary>
    [JsonPropertyName("available")]
    public IReadOnlyList<IReadOnlyList<QuantizedMeshTileRange>> Available { get; init; } = [];

    /// <summary>Dataset coverage bounds and zoom limits.</summary>
    [JsonPropertyName("coverage")]
    public TerrainCoverageMetadata Coverage { get; init; } = new();

    /// <summary>Availability of Terrain-RGB and Quantized-Mesh formats.</summary>
    [JsonPropertyName("capabilities")]
    public TerrainCapabilitiesMetadata Capabilities { get; init; } = new();

    /// <summary>Hypermedia links across terrain formats.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<TerrainLinkMetadata> Links { get; init; } = [];

    /// <summary>Underlying raster dataset source metadata.</summary>
    [JsonPropertyName("source")]
    public TerrainSourceMetadata Source { get; init; } = new();

    /// <summary>Whether quantized-mesh serving is supported for this dataset.</summary>
    [JsonPropertyName("supported")]
    public bool Supported { get; init; }

    /// <summary>Diagnostic reasons when <see cref="Supported"/> is <c>false</c>.</summary>
    [JsonPropertyName("unsupportedReasons")]
    public IReadOnlyList<string> UnsupportedReasons { get; init; } = [];
}

/// <summary>Inclusive TMS tile coordinate range at a single zoom level.</summary>
public sealed class QuantizedMeshTileRange
{
    /// <summary>Starting tile column.</summary>
    [JsonPropertyName("startX")]
    public int StartX { get; init; }

    /// <summary>Starting tile row.</summary>
    [JsonPropertyName("startY")]
    public int StartY { get; init; }

    /// <summary>Ending tile column (inclusive).</summary>
    [JsonPropertyName("endX")]
    public int EndX { get; init; }

    /// <summary>Ending tile row (inclusive).</summary>
    [JsonPropertyName("endY")]
    public int EndY { get; init; }
}

/// <summary>Request parameters for a Cesium Quantized-Mesh TMS terrain tile.</summary>
public sealed record QuantizedMeshTileRequest
{
    /// <summary>TMS zoom level.</summary>
    public int Z { get; init; }

    /// <summary>TMS tile column.</summary>
    public int X { get; init; }

    /// <summary>TMS tile row.</summary>
    public int Y { get; init; }

    /// <summary>When <c>true</c>, requests the <c>octvertexnormals</c> vertex-normal extension.</summary>
    public bool IncludeOctVertexNormals { get; init; }
}

/// <summary>Parsed 88-byte binary header of a Cesium <c>quantized-mesh-1.0</c> tile.</summary>
public sealed record QuantizedMeshHeader
{
    /// <summary>ECEF X coordinate of the tile center.</summary>
    public double CenterX { get; init; }

    /// <summary>ECEF Y coordinate of the tile center.</summary>
    public double CenterY { get; init; }

    /// <summary>ECEF Z coordinate of the tile center.</summary>
    public double CenterZ { get; init; }

    /// <summary>Minimum elevation height in meters within the tile.</summary>
    public float MinimumHeight { get; init; }

    /// <summary>Maximum elevation height in meters within the tile.</summary>
    public float MaximumHeight { get; init; }

    /// <summary>ECEF X coordinate of the bounding sphere center.</summary>
    public double BoundingSphereCenterX { get; init; }

    /// <summary>ECEF Y coordinate of the bounding sphere center.</summary>
    public double BoundingSphereCenterY { get; init; }

    /// <summary>ECEF Z coordinate of the bounding sphere center.</summary>
    public double BoundingSphereCenterZ { get; init; }

    /// <summary>Bounding sphere radius in meters.</summary>
    public double BoundingSphereRadius { get; init; }

    /// <summary>ECEF X coordinate of the horizon occlusion point.</summary>
    public double HorizonOcclusionPointX { get; init; }

    /// <summary>ECEF Y coordinate of the horizon occlusion point.</summary>
    public double HorizonOcclusionPointY { get; init; }

    /// <summary>ECEF Z coordinate of the horizon occlusion point.</summary>
    public double HorizonOcclusionPointZ { get; init; }
}
