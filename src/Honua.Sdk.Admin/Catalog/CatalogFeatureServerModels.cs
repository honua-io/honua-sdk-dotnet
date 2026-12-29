// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Catalog;

internal sealed class CatalogFeatureServerServiceInfo
{
    [JsonPropertyName("serviceDescription")]
    public string? ServiceDescription { get; set; }

    [JsonPropertyName("capabilities")]
    public string? Capabilities { get; set; }

    [JsonPropertyName("initialExtent")]
    public CatalogFeatureServerExtent? InitialExtent { get; set; }

    [JsonPropertyName("fullExtent")]
    public CatalogFeatureServerExtent? FullExtent { get; set; }

    [JsonPropertyName("layers")]
    public IReadOnlyList<CatalogFeatureServerLayerSummary>? Layers { get; set; }

    [JsonPropertyName("tables")]
    public IReadOnlyList<CatalogFeatureServerLayerSummary>? Tables { get; set; }

    [JsonIgnore]
    public IEnumerable<CatalogFeatureServerLayerSummary> LayersAndTables => (Layers ?? []).Concat(Tables ?? []);

    [JsonIgnore]
    public bool NamesEveryGeometryType => (Layers ?? []).All(layer => layer.GeometryType is not null);
}

internal sealed class CatalogFeatureServerLayerSummary
{
    [JsonRequired]
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("geometryType")]
    public string? GeometryType { get; set; }
}

internal sealed class CatalogFeatureServerLayerInfo
{
    [JsonRequired]
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonPropertyName("geometryType")]
    public string? GeometryType { get; set; }

    [JsonPropertyName("spatialReference")]
    public CatalogFeatureServerSpatialReference? SpatialReference { get; set; }

    [JsonPropertyName("extent")]
    public CatalogFeatureServerExtent? Extent { get; set; }

    [JsonPropertyName("objectIdField")]
    public string? ObjectIdField { get; set; }

    [JsonPropertyName("globalIdField")]
    public string? GlobalIdField { get; set; }

    [JsonPropertyName("capabilities")]
    public string? Capabilities { get; set; }

    [JsonPropertyName("hasAttachments")]
    public bool HasAttachments { get; set; }

    [JsonPropertyName("supportsStatistics")]
    public bool SupportsStatistics { get; set; }
}

internal sealed class CatalogFeatureServerExtent
{
    [JsonPropertyName("xmin")]
    public double XMin { get; set; }

    [JsonPropertyName("ymin")]
    public double YMin { get; set; }

    [JsonPropertyName("xmax")]
    public double XMax { get; set; }

    [JsonPropertyName("ymax")]
    public double YMax { get; set; }

    [JsonPropertyName("spatialReference")]
    public CatalogFeatureServerSpatialReference? SpatialReference { get; set; }
}

internal sealed class CatalogFeatureServerSpatialReference
{
    [JsonPropertyName("wkid")]
    public int Wkid { get; set; }

    [JsonPropertyName("latestWkid")]
    public int LatestWkid { get; set; }

    [JsonPropertyName("wkt")]
    public string? Wkt { get; set; }
}
