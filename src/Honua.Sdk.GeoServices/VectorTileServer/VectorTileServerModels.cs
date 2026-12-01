// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.VectorTileServer;

/// <summary>Service metadata returned by <c>GET /rest/services/{serviceId}/VectorTileServer</c>.</summary>
public sealed class VectorTileServerMetadata
{
    /// <summary>Service display name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Capabilities string advertised by the service (typically <c>TilesOnly</c>).</summary>
    [JsonPropertyName("capabilities")]
    public string Capabilities { get; init; } = string.Empty;

    /// <summary>Vector tile service type (typically <c>indexedVector</c>).</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>Relative tile URI templates exposed by the service.</summary>
    [JsonPropertyName("tiles")]
    public IReadOnlyList<string> Tiles { get; init; } = [];

    /// <summary>Whether tile export is permitted.</summary>
    [JsonPropertyName("exportTilesAllowed")]
    public bool ExportTilesAllowed { get; init; }

    /// <summary>Minimum supported level of detail.</summary>
    [JsonPropertyName("minLOD")]
    public int MinLod { get; init; }

    /// <summary>Maximum supported level of detail.</summary>
    [JsonPropertyName("maxLOD")]
    public int MaxLod { get; init; }

    /// <summary>Relative path to the default styles resource.</summary>
    [JsonPropertyName("defaultStyles")]
    public string DefaultStyles { get; init; } = string.Empty;

    /// <summary>Relative path to the tile-availability map resource.</summary>
    [JsonPropertyName("tileMap")]
    public string TileMap { get; init; } = string.Empty;

    /// <summary>Tiling scheme descriptor for the vector tile service.</summary>
    [JsonPropertyName("tileInfo")]
    public VectorTileInfo? TileInfo { get; init; }

    /// <summary>Full spatial extent of the service.</summary>
    [JsonPropertyName("fullExtent")]
    public VectorTileExtent? FullExtent { get; init; }

    /// <summary>Initial spatial extent of the service.</summary>
    [JsonPropertyName("initialExtent")]
    public VectorTileExtent? InitialExtent { get; init; }
}

/// <summary>Tiling scheme metadata for a VectorTileServer service.</summary>
public sealed class VectorTileInfo
{
    /// <summary>Tile height in logical pixels.</summary>
    [JsonPropertyName("rows")]
    public int Rows { get; init; }

    /// <summary>Tile width in logical pixels.</summary>
    [JsonPropertyName("cols")]
    public int Cols { get; init; }

    /// <summary>Rendering DPI.</summary>
    [JsonPropertyName("dpi")]
    public int Dpi { get; init; }

    /// <summary>Tile payload format (typically <c>pbf</c>).</summary>
    [JsonPropertyName("format")]
    public string Format { get; init; } = string.Empty;

    /// <summary>Tiling scheme origin point.</summary>
    [JsonPropertyName("origin")]
    public VectorTileOrigin? Origin { get; init; }

    /// <summary>Spatial reference of the tiling scheme.</summary>
    [JsonPropertyName("spatialReference")]
    public VectorTileSpatialReference? SpatialReference { get; init; }

    /// <summary>Levels of detail defined for the tiling scheme.</summary>
    [JsonPropertyName("lods")]
    public IReadOnlyList<VectorTileLevelOfDetail> Lods { get; init; } = [];
}

/// <summary>Origin coordinate for a vector tile matrix.</summary>
public sealed class VectorTileOrigin
{
    /// <summary>Horizontal origin coordinate.</summary>
    [JsonPropertyName("x")]
    public double X { get; init; }

    /// <summary>Vertical origin coordinate.</summary>
    [JsonPropertyName("y")]
    public double Y { get; init; }
}

/// <summary>Spatial reference identifier for vector tile metadata and extents.</summary>
public sealed class VectorTileSpatialReference
{
    /// <summary>Well-known spatial reference ID.</summary>
    [JsonPropertyName("wkid")]
    public int Wkid { get; init; }

    /// <summary>Latest well-known spatial reference ID, if different.</summary>
    [JsonPropertyName("latestWkid")]
    public int? LatestWkid { get; init; }
}

/// <summary>Single level of detail in a VectorTileServer tiling scheme.</summary>
public sealed class VectorTileLevelOfDetail
{
    /// <summary>Zoom level index.</summary>
    [JsonPropertyName("level")]
    public int Level { get; init; }

    /// <summary>Map units per pixel at this level.</summary>
    [JsonPropertyName("resolution")]
    public double Resolution { get; init; }

    /// <summary>Nominal map scale denominator at this level.</summary>
    [JsonPropertyName("scale")]
    public double Scale { get; init; }
}

/// <summary>Bounding extent for a VectorTileServer service.</summary>
public sealed class VectorTileExtent
{
    /// <summary>Minimum X coordinate.</summary>
    [JsonPropertyName("xmin")]
    public double Xmin { get; init; }

    /// <summary>Minimum Y coordinate.</summary>
    [JsonPropertyName("ymin")]
    public double Ymin { get; init; }

    /// <summary>Maximum X coordinate.</summary>
    [JsonPropertyName("xmax")]
    public double Xmax { get; init; }

    /// <summary>Maximum Y coordinate.</summary>
    [JsonPropertyName("ymax")]
    public double Ymax { get; init; }

    /// <summary>Spatial reference of the extent coordinates.</summary>
    [JsonPropertyName("spatialReference")]
    public VectorTileSpatialReference? SpatialReference { get; init; }
}

/// <summary>Tile-availability map returned by <c>GET .../VectorTileServer/tilemap</c>.</summary>
public sealed class VectorTileMapResponse
{
    /// <summary>Whether the server adjusted the requested tile block location.</summary>
    [JsonPropertyName("adjusted")]
    public bool Adjusted { get; init; }

    /// <summary>Grid bounds of the returned availability block.</summary>
    [JsonPropertyName("location")]
    public VectorTileMapLocation Location { get; init; } = new();

    /// <summary>Row-major availability flags (<c>1</c> when tile exists, <c>0</c> otherwise).</summary>
    [JsonPropertyName("data")]
    public IReadOnlyList<int> Data { get; init; } = [];
}

/// <summary>Grid location of a VectorTileServer tile-availability block.</summary>
public sealed class VectorTileMapLocation
{
    /// <summary>Leftmost tile column (X).</summary>
    [JsonPropertyName("left")]
    public int Left { get; init; }

    /// <summary>Topmost tile row (Y).</summary>
    [JsonPropertyName("top")]
    public int Top { get; init; }

    /// <summary>Block width in tiles.</summary>
    [JsonPropertyName("width")]
    public int Width { get; init; }

    /// <summary>Block height in tiles.</summary>
    [JsonPropertyName("height")]
    public int Height { get; init; }
}

/// <summary>Tile coordinates for a VectorTileServer PBF tile request.</summary>
public readonly record struct VectorTileCoordinates(int Z, int Y, int X);

/// <summary>Request parameters for a VectorTileServer tilemap block query.</summary>
public sealed record VectorTileMapRequest
{
    /// <summary>Zoom level index.</summary>
    public int Z { get; init; }

    /// <summary>Topmost tile row (Y).</summary>
    public int Y { get; init; }

    /// <summary>Leftmost tile column (X).</summary>
    public int X { get; init; }

    /// <summary>Block width in tiles.</summary>
    public int Width { get; init; }

    /// <summary>Block height in tiles.</summary>
    public int Height { get; init; }
}

/// <summary>Request parameters for a VectorTileServer font glyph PBF range.</summary>
public sealed record VectorTileFontRangeRequest
{
    /// <summary>Font stack name (for example <c>DejaVu Sans Regular</c>).</summary>
    public required string FontStack { get; init; }

    /// <summary>Glyph range (for example <c>0-255</c>).</summary>
    public required string Range { get; init; }
}

/// <summary>Protobuf vector tile payload returned by <c>GET .../VectorTileServer/tile/{z}/{y}/{x}.pbf</c>.</summary>
public sealed class VectorTileData
{
    /// <summary>Raw MVT protobuf bytes (empty when the server returned HTTP 204 No Content).</summary>
    public ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>HTTP media type returned by the server.</summary>
    public string? ContentType { get; init; }

    /// <summary>Entity tag returned by the server, if present.</summary>
    public string? ETag { get; init; }

    /// <summary>Whether the tile contained no features (HTTP 204 No Content or empty payload).</summary>
    public bool IsEmpty => Bytes.IsEmpty;
}

/// <summary>Binary resource payload (such as sprites or font glyphs) returned by VectorTileServer.</summary>
public sealed class VectorTileBinaryResource
{
    /// <summary>Raw resource bytes.</summary>
    public ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>HTTP media type returned by the server.</summary>
    public string? ContentType { get; init; }
}
