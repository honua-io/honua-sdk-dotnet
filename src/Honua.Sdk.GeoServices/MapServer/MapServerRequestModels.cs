// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.MapServer;

/// <summary>Request parameters for <c>MapServer/export</c>.</summary>
public sealed record MapServerExportRequest
{
    /// <summary>Bounding box string formatted as <c>xmin,ymin,xmax,ymax</c>.</summary>
    public required string BoundingBox { get; init; }

    /// <summary>Output image width in pixels.</summary>
    public int Width { get; init; } = 512;

    /// <summary>Output image height in pixels.</summary>
    public int Height { get; init; } = 512;

    /// <summary>Output image DPI (defaults to 96).</summary>
    public int Dpi { get; init; } = 96;

    /// <summary>Image encoding format (for example <c>png</c>, <c>png32</c>, <c>jpg</c>, <c>webp</c>).</summary>
    public string ImageFormat { get; init; } = "png";

    /// <summary>Whether the rendered image background is transparent.</summary>
    public bool Transparent { get; init; } = true;

    /// <summary>Optional layer visibility filter (for example <c>show:0,1</c>).</summary>
    public string? Layers { get; init; }

    /// <summary>Optional bounding box spatial reference WKID or JSON.</summary>
    public string? BoundingBoxCrs { get; init; }

    /// <summary>Optional output image spatial reference WKID or JSON.</summary>
    public string? ImageCrs { get; init; }

    /// <summary>Optional background color hex string.</summary>
    public string? BackgroundColor { get; init; }

    /// <summary>Optional response format (<c>image</c> or <c>json</c>; defaults to <c>image</c>).</summary>
    public string ResponseFormat { get; init; } = "image";
}

/// <summary>Request parameters for <c>MapServer/identify</c>.</summary>
public sealed record MapServerIdentifyRequest
{
    /// <summary>Query geometry string (for example <c>-122.4,37.7</c> or GeoServices geometry JSON).</summary>
    public required string Geometry { get; init; }

    /// <summary>GeoServices geometry type (defaults to <c>esriGeometryPoint</c>).</summary>
    public string GeometryType { get; init; } = "esriGeometryPoint";

    /// <summary>Map extent formatted as <c>xmin,ymin,xmax,ymax</c>.</summary>
    public required string MapExtent { get; init; }

    /// <summary>Image display formatted as <c>width,height,dpi</c> (for example <c>800,600,96</c>).</summary>
    public required string ImageDisplay { get; init; }

    /// <summary>Search tolerance in screen pixels (defaults to 3).</summary>
    public int Tolerance { get; init; } = 3;

    /// <summary>Spatial reference WKID or JSON for the input geometry and map extent.</summary>
    public string? Crs { get; init; }

    /// <summary>Layer selection clause (for example <c>top</c>, <c>visible</c>, <c>all:0,1</c>).</summary>
    public string? Layers { get; init; }

    /// <summary>Optional per-layer filter definitions.</summary>
    public string? LayerDefinitions { get; init; }

    /// <summary>Whether to include feature geometries in identify results.</summary>
    public bool IncludeGeometry { get; init; } = true;
}

/// <summary>Request parameters for <c>MapServer/find</c>.</summary>
public sealed record MapServerFindRequest
{
    /// <summary>Search text to match against target layer fields.</summary>
    public required string SearchText { get; init; }

    /// <summary>Layer IDs to search.</summary>
    public required IReadOnlyList<int> LayerIds { get; init; }

    /// <summary>Optional field names to search.</summary>
    public IReadOnlyList<string>? SearchFields { get; init; }

    /// <summary>Whether to match substrings rather than exact equality (defaults to <c>true</c>).</summary>
    public bool Contains { get; init; } = true;

    /// <summary>Optional output spatial reference WKID.</summary>
    public string? OutputCrs { get; init; }

    /// <summary>Optional per-layer filter definitions.</summary>
    public string? LayerDefinitions { get; init; }

    /// <summary>Whether to include feature geometries in find results.</summary>
    public bool IncludeGeometry { get; init; } = true;
}

/// <summary>Optional request parameters for <c>MapServer/legend</c>.</summary>
public sealed record MapServerLegendRequest
{
    /// <summary>Optional swatch size in pixels.</summary>
    public int? Size { get; init; }

    /// <summary>Optional dynamic layers JSON definition.</summary>
    public string? DynamicLayers { get; init; }
}

/// <summary>Coordinates for fetching a cached MapServer raster tile (<c>/tile/{z}/{y}/{x}</c>).</summary>
public sealed record MapServerTileRequest
{
    /// <summary>Tile zoom level.</summary>
    public required int Z { get; init; }

    /// <summary>Tile row index (Y).</summary>
    public required int Y { get; init; }

    /// <summary>Tile column index (X).</summary>
    public required int X { get; init; }
}
