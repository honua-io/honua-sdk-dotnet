// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.MapServer;

/// <summary>Spatial reference metadata returned by MapServer endpoints.</summary>
public sealed record MapServerSpatialReference
{
    /// <summary>Well-known spatial reference ID.</summary>
    [JsonPropertyName("wkid")]
    public int? Wkid { get; init; }

    /// <summary>Latest well-known spatial reference ID.</summary>
    [JsonPropertyName("latestWkid")]
    public int? LatestWkid { get; init; }

    /// <summary>Well-known text definition, when supplied.</summary>
    [JsonPropertyName("wkt")]
    public string? Wkt { get; init; }
}

/// <summary>Geographic or projected extent rectangle returned by MapServer endpoints.</summary>
public sealed record MapServerExtent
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

    /// <summary>Spatial reference of the extent.</summary>
    [JsonPropertyName("spatialReference")]
    public MapServerSpatialReference? SpatialReference { get; init; }
}

/// <summary>Layer summary advertised by MapServer service metadata.</summary>
public sealed record MapServerLayerSummary
{
    /// <summary>Layer integer identifier.</summary>
    [JsonPropertyName("id")]
    public int Id { get; init; }

    /// <summary>Layer display name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Parent layer identifier (-1 for root layers).</summary>
    [JsonPropertyName("parentLayerId")]
    public int ParentLayerId { get; init; } = -1;

    /// <summary>Whether the layer is visible by default.</summary>
    [JsonPropertyName("defaultVisibility")]
    public bool DefaultVisibility { get; init; }

    /// <summary>Minimum display scale denominator.</summary>
    [JsonPropertyName("minScale")]
    public double? MinScale { get; init; }

    /// <summary>Maximum display scale denominator.</summary>
    [JsonPropertyName("maxScale")]
    public double? MaxScale { get; init; }
}

/// <summary>Service-level metadata returned by <c>GET /rest/services/{serviceId}/MapServer?f=json</c>.</summary>
public sealed record MapServerServiceInfo
{
    /// <summary>Service description.</summary>
    [JsonPropertyName("serviceDescription")]
    public string? ServiceDescription { get; init; }

    /// <summary>Map display name.</summary>
    [JsonPropertyName("mapName")]
    public string? MapName { get; init; }

    /// <summary>Detailed description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Copyright attribution text.</summary>
    [JsonPropertyName("copyrightText")]
    public string? CopyrightText { get; init; }

    /// <summary>Service spatial reference.</summary>
    [JsonPropertyName("spatialReference")]
    public MapServerSpatialReference? SpatialReference { get; init; }

    /// <summary>Published map layers.</summary>
    [JsonPropertyName("layers")]
    public IReadOnlyList<MapServerLayerSummary> Layers { get; init; } = [];

    /// <summary>Whether dynamic layers are supported.</summary>
    [JsonPropertyName("supportsDynamicLayers")]
    public bool SupportsDynamicLayers { get; init; }

    /// <summary>Whether the service exposes a fused tile cache.</summary>
    [JsonPropertyName("singleFusedMapCache")]
    public bool SingleFusedMapCache { get; init; }

    /// <summary>Comma-separated supported image format types.</summary>
    [JsonPropertyName("supportedImageFormatTypes")]
    public string? SupportedImageFormatTypes { get; init; }

    /// <summary>Comma-separated advertised capabilities.</summary>
    [JsonPropertyName("capabilities")]
    public string? Capabilities { get; init; }

    /// <summary>Full service extent.</summary>
    [JsonPropertyName("fullExtent")]
    public MapServerExtent? FullExtent { get; init; }

    /// <summary>Initial map extent.</summary>
    [JsonPropertyName("initialExtent")]
    public MapServerExtent? InitialExtent { get; init; }

    /// <summary>Map units identifier.</summary>
    [JsonPropertyName("units")]
    public string? Units { get; init; }

    /// <summary>Maximum export image width in pixels.</summary>
    [JsonPropertyName("maxImageWidth")]
    public int MaxImageWidth { get; init; }

    /// <summary>Maximum export image height in pixels.</summary>
    [JsonPropertyName("maxImageHeight")]
    public int MaxImageHeight { get; init; }

    /// <summary>Maximum features returned per query.</summary>
    [JsonPropertyName("maxRecordCount")]
    public int MaxRecordCount { get; init; }
}

/// <summary>JSON metadata returned by <c>MapServer/export?f=json</c>.</summary>
public sealed record MapServerExportImageMetadata
{
    /// <summary>URL to the exported image.</summary>
    [JsonPropertyName("href")]
    public string? Href { get; init; }

    /// <summary>Image width in pixels.</summary>
    [JsonPropertyName("width")]
    public int Width { get; init; }

    /// <summary>Image height in pixels.</summary>
    [JsonPropertyName("height")]
    public int Height { get; init; }

    /// <summary>Rendered map extent.</summary>
    [JsonPropertyName("extent")]
    public MapServerExtent? Extent { get; init; }

    /// <summary>Rendered map scale denominator.</summary>
    [JsonPropertyName("scale")]
    public double? Scale { get; init; }
}

/// <summary>Result returned from <see cref="IHonuaMapServerClient.ExportMapAsync"/>.</summary>
public sealed record MapServerExportResult
{
    /// <summary>Exported binary image bytes (empty when <see cref="Metadata"/> was requested with <c>f=json</c>).</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches SDK binary payload conventions.")]
    public byte[] ImageBytes { get; init; } = [];

    /// <summary>Response MIME content type.</summary>
    public required string ContentType { get; init; }

    /// <summary>Parsed JSON export metadata when <c>f=json</c> was requested.</summary>
    public MapServerExportImageMetadata? Metadata { get; init; }
}

/// <summary>Single feature match returned by <c>MapServer/identify</c>.</summary>
public sealed record MapServerIdentifyResultItem
{
    /// <summary>Matched layer ID.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Matched layer name.</summary>
    [JsonPropertyName("layerName")]
    public string? LayerName { get; init; }

    /// <summary>Primary display field name.</summary>
    [JsonPropertyName("displayFieldName")]
    public string? DisplayFieldName { get; init; }

    /// <summary>Formatted display value.</summary>
    [JsonPropertyName("value")]
    public string? Value { get; init; }

    /// <summary>Feature attribute map.</summary>
    [JsonPropertyName("attributes")]
    public IReadOnlyDictionary<string, JsonElement>? Attributes { get; init; }

    /// <summary>GeoServices geometry type string.</summary>
    [JsonPropertyName("geometryType")]
    public string? GeometryType { get; init; }

    /// <summary>Raw GeoServices geometry JSON element.</summary>
    [JsonPropertyName("geometry")]
    public JsonElement? Geometry { get; init; }
}

/// <summary>Response returned by <c>MapServer/identify</c>.</summary>
public sealed record MapServerIdentifyResponse
{
    /// <summary>Identified feature results.</summary>
    [JsonPropertyName("results")]
    public IReadOnlyList<MapServerIdentifyResultItem> Results { get; init; } = [];
}

/// <summary>Single feature match returned by <c>MapServer/find</c>.</summary>
public sealed record MapServerFindResultItem
{
    /// <summary>Matched layer ID.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Matched layer name.</summary>
    [JsonPropertyName("layerName")]
    public string? LayerName { get; init; }

    /// <summary>Primary display field name.</summary>
    [JsonPropertyName("displayFieldName")]
    public string? DisplayFieldName { get; init; }

    /// <summary>Name of the field that matched <c>searchText</c>.</summary>
    [JsonPropertyName("foundFieldName")]
    public string? FoundFieldName { get; init; }

    /// <summary>Matched display value.</summary>
    [JsonPropertyName("value")]
    public string? Value { get; init; }

    /// <summary>Feature attribute map.</summary>
    [JsonPropertyName("attributes")]
    public IReadOnlyDictionary<string, JsonElement>? Attributes { get; init; }

    /// <summary>GeoServices geometry type string.</summary>
    [JsonPropertyName("geometryType")]
    public string? GeometryType { get; init; }

    /// <summary>Raw GeoServices geometry JSON element.</summary>
    [JsonPropertyName("geometry")]
    public JsonElement? Geometry { get; init; }
}

/// <summary>Response returned by <c>MapServer/find</c>.</summary>
public sealed record MapServerFindResponse
{
    /// <summary>Matched find results.</summary>
    [JsonPropertyName("results")]
    public IReadOnlyList<MapServerFindResultItem> Results { get; init; } = [];
}

/// <summary>Single legend swatch entry for a MapServer layer.</summary>
public sealed record MapServerLegendEntry
{
    /// <summary>Legend label text.</summary>
    [JsonPropertyName("label")]
    public string? Label { get; init; }

    /// <summary>Classified attribute values represented by this swatch.</summary>
    [JsonPropertyName("values")]
    public IReadOnlyList<string>? Values { get; init; }

    /// <summary>Base64-encoded swatch image data.</summary>
    [JsonPropertyName("imageData")]
    public string? ImageData { get; init; }

    /// <summary>Swatch MIME type.</summary>
    [JsonPropertyName("contentType")]
    public string ContentType { get; init; } = "image/png";

    /// <summary>Swatch width in pixels.</summary>
    [JsonPropertyName("width")]
    public int Width { get; init; }

    /// <summary>Swatch height in pixels.</summary>
    [JsonPropertyName("height")]
    public int Height { get; init; }
}

/// <summary>Legend section for one MapServer layer.</summary>
public sealed record MapServerLegendLayer
{
    /// <summary>Layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Layer display name.</summary>
    [JsonPropertyName("layerName")]
    public string? LayerName { get; init; }

    /// <summary>Layer type name.</summary>
    [JsonPropertyName("layerType")]
    public string? LayerType { get; init; }

    /// <summary>Minimum scale denominator.</summary>
    [JsonPropertyName("minScale")]
    public double? MinScale { get; init; }

    /// <summary>Maximum scale denominator.</summary>
    [JsonPropertyName("maxScale")]
    public double? MaxScale { get; init; }

    /// <summary>Legend swatch entries for the layer.</summary>
    [JsonPropertyName("legend")]
    public IReadOnlyList<MapServerLegendEntry> Legend { get; init; } = [];
}

/// <summary>Response returned by <c>MapServer/legend</c>.</summary>
public sealed record MapServerLegendResponse
{
    /// <summary>Layer legend entries.</summary>
    [JsonPropertyName("layers")]
    public IReadOnlyList<MapServerLegendLayer> Layers { get; init; } = [];
}

/// <summary>Binary raster tile returned by <c>MapServer/tile/{z}/{y}/{x}</c>.</summary>
public sealed record MapServerTileResult
{
    /// <summary>Tile image bytes.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches SDK binary payload conventions.")]
    public required byte[] Data { get; init; }

    /// <summary>Tile MIME content type.</summary>
    public required string ContentType { get; init; }

    /// <summary>Optional HTTP ETag header value.</summary>
    public string? ETag { get; init; }
}
