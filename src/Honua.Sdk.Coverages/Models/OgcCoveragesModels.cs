// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Coverages.Models;

/// <summary>Hypermedia link returned by OGC API Coverages resources.</summary>
public sealed record OgcCoverageLink
{
    /// <summary>Target URI reference.</summary>
    [JsonPropertyName("href")]
    public string Href { get; init; } = string.Empty;

    /// <summary>Link relation type.</summary>
    [JsonPropertyName("rel")]
    public string? Rel { get; init; }

    /// <summary>Media type of the linked resource.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Human-readable link title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Whether <see cref="Href"/> is a URI template.</summary>
    [JsonPropertyName("templated")]
    public bool? Templated { get; init; }

    /// <summary>Language tag for the linked resource.</summary>
    [JsonPropertyName("hreflang")]
    public string? HrefLang { get; init; }
}

/// <summary>Landing page returned by <c>GET /ogc/coverages</c>.</summary>
public sealed record OgcCoveragesLandingPage
{
    /// <summary>Service title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Service description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Navigation links to API definition, conformance, and collections.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<OgcCoverageLink> Links { get; init; } = [];
}

/// <summary>Conformance declaration returned by <c>GET /ogc/coverages/conformance</c>.</summary>
public sealed record OgcCoveragesConformance
{
    /// <summary>Conformance class URIs implemented by the server.</summary>
    [JsonPropertyName("conformsTo")]
    public IReadOnlyList<string> ConformsTo { get; init; } = [];

    /// <summary>Optional navigation links.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<OgcCoverageLink>? Links { get; init; }
}

internal sealed record OgcCoverageCollectionsResponse
{
    [JsonPropertyName("collections")]
    public IReadOnlyList<OgcCoverageCollection>? Collections { get; init; }

    [JsonPropertyName("links")]
    public IReadOnlyList<OgcCoverageLink>? Links { get; init; }
}

/// <summary>Metadata describing a single OGC API Coverages collection.</summary>
public sealed record OgcCoverageCollection
{
    /// <summary>Collection identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Human-readable collection title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Human-readable collection description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Item type advertised by the collection.</summary>
    [JsonPropertyName("itemType")]
    public string? ItemType { get; init; }

    /// <summary>Spatial and temporal extent of the coverage.</summary>
    [JsonPropertyName("extent")]
    public OgcCoverageExtent? Extent { get; init; }

    /// <summary>Navigation links for the collection, schema, and coverage endpoints.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<OgcCoverageLink> Links { get; init; } = [];

    /// <summary>Supported output and subsetting CRS identifiers.</summary>
    [JsonPropertyName("crs")]
    public IReadOnlyList<string>? Crs { get; init; }

    /// <summary>Native storage CRS identifier.</summary>
    [JsonPropertyName("storageCrs")]
    public string? StorageCrs { get; init; }

    /// <summary>Grid geometry metadata for raster coverages.</summary>
    [JsonPropertyName("grid")]
    public OgcCoverageGrid? Grid { get; init; }

    /// <summary>Axis domain summary for the coverage.</summary>
    [JsonPropertyName("domain")]
    public OgcCoverageDomain? Domain { get; init; }

    /// <summary>CIS-style domainset descriptor when advertised by the server.</summary>
    [JsonPropertyName("domainset")]
    public OgcCoverageDomainSet? DomainSet { get; init; }

    /// <summary>CIS-style rangetype descriptor when advertised by the server.</summary>
    [JsonPropertyName("rangetype")]
    public OgcCoverageRangeType? RangeType { get; init; }

    /// <summary>Default band names returned when <c>properties</c> is omitted.</summary>
    [JsonPropertyName("defaultFields")]
    public IReadOnlyList<string>? DefaultFields { get; init; }
}

/// <summary>Spatial and temporal extent for an OGC coverage collection.</summary>
public sealed record OgcCoverageExtent
{
    /// <summary>Spatial extent of the coverage.</summary>
    [JsonPropertyName("spatial")]
    public OgcCoverageSpatialExtent? Spatial { get; init; }

    /// <summary>Temporal extent of the coverage, when present.</summary>
    [JsonPropertyName("temporal")]
    public OgcCoverageTemporalExtent? Temporal { get; init; }
}

/// <summary>Spatial extent of a coverage collection.</summary>
public sealed record OgcCoverageSpatialExtent
{
    /// <summary>Bounding boxes in <see cref="Crs"/> or CRS84 by default.</summary>
    [JsonPropertyName("bbox")]
    public IReadOnlyList<IReadOnlyList<double>>? Bbox { get; init; }

    /// <summary>Bounding boxes expressed in the native storage CRS, when advertised.</summary>
    [JsonPropertyName("storageCrsBbox")]
    public IReadOnlyList<IReadOnlyList<double>>? StorageCrsBbox { get; init; }

    /// <summary>CRS URI of <see cref="Bbox"/>.</summary>
    [JsonPropertyName("crs")]
    public string? Crs { get; init; }
}

/// <summary>Temporal extent of a coverage collection.</summary>
public sealed record OgcCoverageTemporalExtent
{
    /// <summary>Temporal intervals represented as start/end ISO-8601 string pairs.</summary>
    [JsonPropertyName("interval")]
    public IReadOnlyList<IReadOnlyList<string?>>? Interval { get; init; }

    /// <summary>Temporal reference system URI.</summary>
    [JsonPropertyName("trs")]
    public string? Trs { get; init; }
}

/// <summary>Raster grid dimensions and affine origin/resolution metadata.</summary>
public sealed record OgcCoverageGrid
{
    /// <summary>Grid type.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Ordered grid axis labels.</summary>
    [JsonPropertyName("axisLabels")]
    public IReadOnlyList<string>? AxisLabels { get; init; }

    /// <summary>Grid width in pixels.</summary>
    [JsonPropertyName("width")]
    public int Width { get; init; }

    /// <summary>Grid height in pixels.</summary>
    [JsonPropertyName("height")]
    public int Height { get; init; }

    /// <summary>Grid origin coordinates.</summary>
    [JsonPropertyName("origin")]
    public IReadOnlyList<double>? Origin { get; init; }

    /// <summary>Grid cell resolution per axis.</summary>
    [JsonPropertyName("resolution")]
    public IReadOnlyList<double>? Resolution { get; init; }
}

/// <summary>Axis domain descriptor for an OGC coverage.</summary>
public sealed record OgcCoverageDomain
{
    /// <summary>Domain type.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Named domain axes.</summary>
    [JsonPropertyName("axes")]
    public IReadOnlyDictionary<string, OgcCoverageAxis>? Axes { get; init; }
}

/// <summary>Coordinate range and sample count along a single coverage axis.</summary>
public sealed record OgcCoverageAxis
{
    /// <summary>Start coordinate along the axis.</summary>
    [JsonPropertyName("start")]
    public double Start { get; init; }

    /// <summary>Stop coordinate along the axis.</summary>
    [JsonPropertyName("stop")]
    public double Stop { get; init; }

    /// <summary>Number of samples along the axis.</summary>
    [JsonPropertyName("num")]
    public int Count { get; init; }

    /// <summary>Optional sample spacing along the axis.</summary>
    [JsonPropertyName("resolution")]
    public double? Resolution { get; init; }
}

/// <summary>CIS-compatible domainset wrapper containing a <see cref="GeneralGrid"/>.</summary>
public sealed record OgcCoverageDomainSet
{
    /// <summary>General grid definition.</summary>
    [JsonPropertyName("generalGrid")]
    public OgcCoverageGeneralGrid? GeneralGrid { get; init; }
}

/// <summary>General grid definition inside <see cref="OgcCoverageDomainSet"/>.</summary>
public sealed record OgcCoverageGeneralGrid
{
    /// <summary>CRS URI of the grid.</summary>
    [JsonPropertyName("srsName")]
    public string? SrsName { get; init; }

    /// <summary>Ordered axis labels.</summary>
    [JsonPropertyName("axisLabels")]
    public IReadOnlyList<string>? AxisLabels { get; init; }

    /// <summary>Axis definitions.</summary>
    [JsonPropertyName("axis")]
    public IReadOnlyList<OgcCoverageGridAxis>? Axes { get; init; }
}

/// <summary>Single axis inside <see cref="OgcCoverageGeneralGrid"/>.</summary>
public sealed record OgcCoverageGridAxis
{
    /// <summary>Lower coordinate bound.</summary>
    [JsonPropertyName("lowerBound")]
    public double LowerBound { get; init; }

    /// <summary>Upper coordinate bound.</summary>
    [JsonPropertyName("upperBound")]
    public double UpperBound { get; init; }

    /// <summary>Cell resolution along the axis.</summary>
    [JsonPropertyName("resolution")]
    public double Resolution { get; init; }
}

/// <summary>CIS-compatible range type descriptor listing coverage fields.</summary>
public sealed record OgcCoverageRangeType
{
    /// <summary>Fields in the coverage range type.</summary>
    [JsonPropertyName("field")]
    public IReadOnlyList<OgcCoverageRangeField>? Fields { get; init; }
}

/// <summary>Individual field inside <see cref="OgcCoverageRangeType"/>.</summary>
public sealed record OgcCoverageRangeField
{
    /// <summary>Field or band name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Data type or definition string.</summary>
    [JsonPropertyName("definition")]
    public string? Definition { get; init; }
}

/// <summary>Field-selection JSON Schema returned by <c>GET /ogc/coverages/collections/{collectionId}/schema</c>.</summary>
public sealed record OgcCoverageSchema
{
    /// <summary>JSON Schema dialect URI.</summary>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>Schema root type.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Schema title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Schema description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Selectable band definitions keyed by field name.</summary>
    [JsonPropertyName("properties")]
    public IReadOnlyDictionary<string, OgcCoverageSchemaProperty> Properties { get; init; }
        = new Dictionary<string, OgcCoverageSchemaProperty>();
}

/// <summary>Schema description for a single selectable band in <see cref="OgcCoverageSchema"/>.</summary>
public sealed record OgcCoverageSchemaProperty
{
    /// <summary>JSON Schema primitive type.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Human-readable band title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Human-readable band description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Minimum advertised band value, if known.</summary>
    [JsonPropertyName("minimum")]
    public double? Minimum { get; init; }

    /// <summary>Maximum advertised band value, if known.</summary>
    [JsonPropertyName("maximum")]
    public double? Maximum { get; init; }

    /// <summary>One-based OGC property sequence index.</summary>
    [JsonPropertyName("x-ogc-propertySeq")]
    public int PropertySequence { get; init; }

    /// <summary>Variable type advertised by the server.</summary>
    [JsonPropertyName("x-ogc-variableType")]
    public string? VariableType { get; init; }

    /// <summary>Honua-advertised pixel type string.</summary>
    [JsonPropertyName("x-honua-pixelType")]
    public string? PixelType { get; init; }

    /// <summary>Scalar no-data value for this band, when defined.</summary>
    [JsonPropertyName("x-honua-noDataValue")]
    public double? NoDataValue { get; init; }
}
