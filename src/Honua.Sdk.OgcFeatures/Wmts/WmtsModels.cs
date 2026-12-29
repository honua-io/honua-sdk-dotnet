// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Honua.Sdk.OgcFeatures.Wmts;

/// <summary>Style entry advertised for a WMTS layer.</summary>
public sealed record WmtsStyle
{
    /// <summary>Style identifier.</summary>
    public required string Identifier { get; init; }

    /// <summary>Whether this style is the layer default.</summary>
    public bool IsDefault { get; init; }
}

/// <summary>Layer metadata parsed from a WMTS 1.0.0 <c>GetCapabilities</c> XML document.</summary>
public sealed record WmtsLayerInfo
{
    /// <summary>Layer identifier used in <c>LAYER</c> parameters.</summary>
    public required string Identifier { get; init; }

    /// <summary>Human-readable layer title.</summary>
    public string? Title { get; init; }

    /// <summary>Optional layer abstract.</summary>
    public string? Abstract { get; init; }

    /// <summary>Supported output MIME formats (for example <c>image/png</c>).</summary>
    public IReadOnlyList<string> Formats { get; init; } = [];

    /// <summary>Supported styles.</summary>
    public IReadOnlyList<WmtsStyle> Styles { get; init; } = [];

    /// <summary>Linked tile matrix set identifiers.</summary>
    public IReadOnlyList<string> TileMatrixSets { get; init; } = [];
}

/// <summary>Single zoom level matrix within a WMTS <see cref="WmtsTileMatrixSet"/>.</summary>
public sealed record WmtsTileMatrix
{
    /// <summary>Tile matrix identifier (for example <c>0</c>, <c>1</c>, ...).</summary>
    public required string Identifier { get; init; }

    /// <summary>Scale denominator at this zoom level.</summary>
    public double ScaleDenominator { get; init; }

    /// <summary>Longitude or easting of the top-left corner, also when the supported CRS puts latitude first.</summary>
    public double TopLeftX { get; init; }

    /// <summary>Latitude or northing of the top-left corner.</summary>
    public double TopLeftY { get; init; }

    /// <summary>Tile width in pixels.</summary>
    public int TileWidth { get; init; }

    /// <summary>Tile height in pixels.</summary>
    public int TileHeight { get; init; }

    /// <summary>Number of tile columns at this matrix level.</summary>
    public long MatrixWidth { get; init; }

    /// <summary>Number of tile rows at this matrix level.</summary>
    public long MatrixHeight { get; init; }
}

/// <summary>Tile matrix set definition parsed from WMTS <c>GetCapabilities</c>.</summary>
public sealed record WmtsTileMatrixSet
{
    /// <summary>Tile matrix set identifier (for example <c>GoogleMapsCompatible</c> or <c>WebMercatorQuad</c>).</summary>
    public required string Identifier { get; init; }

    /// <summary>Supported CRS URN or URI.</summary>
    public string? SupportedCrs { get; init; }

    /// <summary>Optional well-known scale set URI.</summary>
    public string? WellKnownScaleSet { get; init; }

    /// <summary>Tile matrices ordered by zoom level.</summary>
    public IReadOnlyList<WmtsTileMatrix> TileMatrices { get; init; } = [];
}

/// <summary>Parsed WMTS 1.0.0 <c>GetCapabilities</c> document.</summary>
public sealed record WmtsCapabilities
{
    /// <summary>WMTS specification version (typically <c>1.0.0</c>).</summary>
    public string? Version { get; init; }

    /// <summary>Service title.</summary>
    public string? Title { get; init; }

    /// <summary>Service abstract.</summary>
    public string? Abstract { get; init; }

    /// <summary>Published WMTS layers.</summary>
    public IReadOnlyList<WmtsLayerInfo> Layers { get; init; } = [];

    /// <summary>Published WMTS tile matrix sets.</summary>
    public IReadOnlyList<WmtsTileMatrixSet> TileMatrixSets { get; init; } = [];
}

/// <summary>Parameters for a WMTS 1.0.0 <c>GetTile</c> request.</summary>
public sealed record WmtsGetTileRequest
{
    /// <summary>Layer identifier.</summary>
    public required string Layer { get; init; }

    /// <summary>Tile matrix set identifier (for example <c>GoogleMapsCompatible</c>).</summary>
    public required string TileMatrixSet { get; init; }

    /// <summary>Tile matrix (zoom level) identifier.</summary>
    public required string TileMatrix { get; init; }

    /// <summary>Zero-based tile row index (Y).</summary>
    public required int TileRow { get; init; }

    /// <summary>Zero-based tile column index (X).</summary>
    public required int TileCol { get; init; }

    /// <summary>Style identifier (defaults to <c>default</c>).</summary>
    public string Style { get; init; } = "default";

    /// <summary>Output MIME format (defaults to <c>image/png</c>).</summary>
    public string Format { get; init; } = "image/png";

    /// <summary>Optional dimension key/value parameters (for example <c>TIME</c>).</summary>
    public IReadOnlyDictionary<string, string>? Dimensions { get; init; }
}

/// <summary>Binary tile returned by WMTS <c>GetTile</c>.</summary>
public sealed record WmtsTileResult
{
    /// <summary>Tile payload bytes.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches SDK binary payload conventions.")]
    public required byte[] Data { get; init; }

    /// <summary>Response MIME content type.</summary>
    public required string ContentType { get; init; }

    /// <summary>Optional HTTP ETag header value.</summary>
    public string? ETag { get; init; }
}
