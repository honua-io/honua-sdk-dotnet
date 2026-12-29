// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Honua.Sdk.OgcFeatures.Wms;

/// <summary>Geographic bounding box declared by a WMS layer.</summary>
public sealed record WmsGeographicBoundingBox
{
    /// <summary>West-bound longitude in degrees.</summary>
    public double WestBoundLongitude { get; init; }

    /// <summary>East-bound longitude in degrees.</summary>
    public double EastBoundLongitude { get; init; }

    /// <summary>South-bound latitude in degrees.</summary>
    public double SouthBoundLatitude { get; init; }

    /// <summary>North-bound latitude in degrees.</summary>
    public double NorthBoundLatitude { get; init; }
}

/// <summary>Named style advertised for a WMS layer.</summary>
public sealed record WmsStyle
{
    /// <summary>Style identifier used in <c>STYLES</c> parameters.</summary>
    public required string Name { get; init; }

    /// <summary>Human-readable style title.</summary>
    public string? Title { get; init; }
}

/// <summary>Layer metadata parsed from a WMS <c>GetCapabilities</c> XML document.</summary>
public sealed record WmsLayerInfo
{
    /// <summary>Queryable/renderable layer identifier.</summary>
    public string? Name { get; init; }

    /// <summary>Human-readable layer title.</summary>
    public string? Title { get; init; }

    /// <summary>Optional layer abstract.</summary>
    public string? Abstract { get; init; }

    /// <summary>Whether the layer supports <c>GetFeatureInfo</c>.</summary>
    public bool Queryable { get; init; }

    /// <summary>Supported CRS/SRS codes for this layer.</summary>
    public IReadOnlyList<string> SupportedCrs { get; init; } = [];

    /// <summary>Named styles available for this layer.</summary>
    public IReadOnlyList<WmsStyle> Styles { get; init; } = [];

    /// <summary>WGS84 geographic bounding box, when declared.</summary>
    public WmsGeographicBoundingBox? GeographicBoundingBox { get; init; }

    /// <summary>Nested child layers.</summary>
    public IReadOnlyList<WmsLayerInfo> Layers { get; init; } = [];
}

/// <summary>Parsed WMS 1.3.0 or 1.1.1 <c>GetCapabilities</c> document.</summary>
public sealed record WmsCapabilities
{
    /// <summary>WMS specification version reported by the server.</summary>
    public string? Version { get; init; }

    /// <summary>Service title.</summary>
    public string? Title { get; init; }

    /// <summary>Service abstract.</summary>
    public string? Abstract { get; init; }

    /// <summary>Supported <c>GetMap</c> output MIME formats.</summary>
    public IReadOnlyList<string> GetMapFormats { get; init; } = [];

    /// <summary>Supported <c>GetFeatureInfo</c> output MIME formats.</summary>
    public IReadOnlyList<string> GetFeatureInfoFormats { get; init; } = [];

    /// <summary>Top-level layers advertised by the WMS service.</summary>
    public IReadOnlyList<WmsLayerInfo> Layers { get; init; } = [];
}

/// <summary>Parameters for a WMS <c>GetMap</c> request.</summary>
public sealed record WmsGetMapRequest
{
    /// <summary>Ordered layer names to render.</summary>
    public required IReadOnlyList<string> Layers { get; init; }

    /// <summary>Bounding box formatted as <c>minx,miny,maxx,maxy</c> in the requested CRS axis order.</summary>
    public required string BoundingBox { get; init; }

    /// <summary>Output image width in pixels.</summary>
    public int Width { get; init; } = 512;

    /// <summary>Output image height in pixels.</summary>
    public int Height { get; init; } = 512;

    /// <summary>Coordinate reference system of the box: <c>EPSG:3857</c>, <c>CRS:84</c>, or <c>EPSG:4326</c>, which puts latitude first in WMS 1.3.0.</summary>
    public string Crs { get; init; } = "EPSG:3857";

    /// <summary>Optional matching style names (empty strings for defaults).</summary>
    public IReadOnlyList<string>? Styles { get; init; }

    /// <summary>Requested MIME format (defaults to <c>image/png</c>).</summary>
    public string Format { get; init; } = "image/png";

    /// <summary>Whether the rendered map background should be transparent.</summary>
    public bool Transparent { get; init; } = true;

    /// <summary>Optional background color hex (for example <c>0xFFFFFF</c>).</summary>
    public string? BackgroundColor { get; init; }

    /// <summary>Optional WMS version override (defaults to client option, <c>1.3.0</c>).</summary>
    public string? Version { get; init; }

    /// <summary>Optional <c>TIME</c> dimension value.</summary>
    public string? Time { get; init; }

    /// <summary>Optional <c>CQL_FILTER</c> expression.</summary>
    public string? CqlFilter { get; init; }
}

/// <summary>Rendered map image returned by WMS <c>GetMap</c>.</summary>
public sealed record WmsMapImage
{
    /// <summary>Image payload bytes.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches SDK binary payload conventions.")]
    public required byte[] Data { get; init; }

    /// <summary>Response MIME content type.</summary>
    public required string ContentType { get; init; }

    /// <summary>Requested image width in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>Requested image height in pixels.</summary>
    public required int Height { get; init; }
}

/// <summary>Parameters for a WMS <c>GetFeatureInfo</c> request.</summary>
public sealed record WmsGetFeatureInfoRequest
{
    /// <summary>Ordered layer names forming the map context.</summary>
    public required IReadOnlyList<string> Layers { get; init; }

    /// <summary>Layer names to query (defaults to <see cref="Layers"/> when omitted).</summary>
    public IReadOnlyList<string>? QueryLayers { get; init; }

    /// <summary>Bounding box formatted as <c>minx,miny,maxx,maxy</c>.</summary>
    public required string BoundingBox { get; init; }

    /// <summary>Map image width in pixels.</summary>
    public int Width { get; init; } = 512;

    /// <summary>Map image height in pixels.</summary>
    public int Height { get; init; } = 512;

    /// <summary>Pixel column coordinate (<c>I</c> in WMS 1.3.0, <c>X</c> in WMS 1.1.1).</summary>
    public required int Column { get; init; }

    /// <summary>Pixel row coordinate (<c>J</c> in WMS 1.3.0, <c>Y</c> in WMS 1.1.1).</summary>
    public required int Row { get; init; }

    /// <summary>Coordinate reference system identifier.</summary>
    public string Crs { get; init; } = "EPSG:3857";

    /// <summary>Requested info MIME format (defaults to <c>application/json</c>).</summary>
    public string InfoFormat { get; init; } = "application/json";

    /// <summary>Optional style names of the map, in the order of <see cref="Layers"/>.</summary>
    public IReadOnlyList<string>? Styles { get; init; }

    /// <summary>Optional <c>TIME</c> dimension value of the map.</summary>
    public string? Time { get; init; }

    /// <summary>Optional <c>CQL_FILTER</c> expression of the map.</summary>
    public string? CqlFilter { get; init; }

    /// <summary>Maximum number of features to return (defaults to 10).</summary>
    public int FeatureCount { get; init; } = 10;

    /// <summary>Optional WMS version override (defaults to client option, <c>1.3.0</c>).</summary>
    public string? Version { get; init; }
}

/// <summary>Result returned by WMS <c>GetFeatureInfo</c>.</summary>
public sealed record WmsFeatureInfoResult
{
    /// <summary>Raw textual response content (JSON, XML/GML, HTML, or plain text).</summary>
    public required string Content { get; init; }

    /// <summary>Response MIME content type.</summary>
    public required string ContentType { get; init; }

    /// <summary>Parsed JSON root element when the response is JSON.</summary>
    public JsonElement? Json { get; init; }
}
