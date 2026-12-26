// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Coverages.Elevation;

/// <summary>Query options for sampling elevation at a single coordinate.</summary>
public sealed record ElevationValueRequest
{
    /// <summary>Horizontal coordinate (longitude when WGS 84).</summary>
    public required double X { get; init; }

    /// <summary>Vertical coordinate (latitude when WGS 84).</summary>
    public required double Y { get; init; }

    /// <summary>Optional spatial reference identifier or CRS string.</summary>
    public string? Srid { get; init; }

    /// <summary>Optional mosaic merge rule (<c>newest</c>, <c>oldest</c>, <c>average</c>, <c>max</c>, or <c>min</c>).</summary>
    public string? MosaicRule { get; init; }
}

/// <summary>Query options for sampling elevation along a WKT LineString.</summary>
public sealed record ElevationProfileRequest
{
    /// <summary>WKT LineString geometry along which elevation is sampled.</summary>
    public required string LineWkt { get; init; }

    /// <summary>Optional number of samples along the line (minimum 2).</summary>
    public int? SampleCount { get; init; }

    /// <summary>Optional sampling interval in meters (positive finite value).</summary>
    public double? IntervalMeters { get; init; }

    /// <summary>Optional spatial reference identifier or CRS string.</summary>
    public string? Srid { get; init; }

    /// <summary>Optional mosaic merge rule (<c>newest</c>, <c>oldest</c>, <c>average</c>, <c>max</c>, or <c>min</c>).</summary>
    public string? MosaicRule { get; init; }
}

/// <summary>Response from <c>GET /elevation/{datasetId}/value</c>.</summary>
public sealed record ElevationValueResponse
{
    /// <summary>Dataset identifier.</summary>
    [JsonPropertyName("datasetId")]
    public string DatasetId { get; init; } = string.Empty;

    /// <summary>Resolved storage layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Sampled elevation value, or <c>null</c> for NoData/out-of-bounds.</summary>
    [JsonPropertyName("elevation")]
    public double? Elevation { get; init; }

    /// <summary>Whether the sampled pixel was NoData.</summary>
    [JsonPropertyName("noData")]
    public bool NoData { get; init; }

    /// <summary>Whether the coordinate fell outside the dataset extent.</summary>
    [JsonPropertyName("outOfBounds")]
    public bool OutOfBounds { get; init; }

    /// <summary>Queried horizontal coordinate.</summary>
    [JsonPropertyName("x")]
    public double X { get; init; }

    /// <summary>Queried vertical coordinate.</summary>
    [JsonPropertyName("y")]
    public double Y { get; init; }

    /// <summary>Resolved query SRID, when known.</summary>
    [JsonPropertyName("querySrid")]
    public int? QuerySrid { get; init; }

    /// <summary>Mosaic rule applied to overlapping rasters.</summary>
    [JsonPropertyName("mosaicRule")]
    public string MosaicRule { get; init; } = string.Empty;

    /// <summary>Source raster provenance metadata.</summary>
    [JsonPropertyName("source")]
    public ElevationSourceMetadata? Source { get; init; }
}

/// <summary>Response from <c>GET /elevation/{datasetId}/profile</c>.</summary>
public sealed record ElevationProfileResponse
{
    /// <summary>Dataset identifier.</summary>
    [JsonPropertyName("datasetId")]
    public string DatasetId { get; init; } = string.Empty;

    /// <summary>Resolved storage layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Number of returned profile samples.</summary>
    [JsonPropertyName("sampleCount")]
    public int SampleCount { get; init; }

    /// <summary>Total length of the queried line in meters.</summary>
    [JsonPropertyName("lineLengthMeters")]
    public double LineLengthMeters { get; init; }

    /// <summary>Resolved SRID of the queried line.</summary>
    [JsonPropertyName("lineSrid")]
    public int LineSrid { get; init; }

    /// <summary>Mosaic rule applied to overlapping rasters.</summary>
    [JsonPropertyName("mosaicRule")]
    public string MosaicRule { get; init; } = string.Empty;

    /// <summary>Whether every returned sample was NoData.</summary>
    [JsonPropertyName("isAllNoData")]
    public bool IsAllNoData { get; init; }

    /// <summary>Ordered elevation samples along the line.</summary>
    [JsonPropertyName("samples")]
    public IReadOnlyList<ElevationProfileSample> Samples { get; init; } = [];

    /// <summary>Source raster provenance metadata.</summary>
    [JsonPropertyName("source")]
    public ElevationSourceMetadata? Source { get; init; }
}

/// <summary>Single ordered sample along an elevation profile.</summary>
public sealed record ElevationProfileSample
{
    /// <summary>Cumulative distance from the start of the line in meters.</summary>
    [JsonPropertyName("distanceMeters")]
    public double DistanceMeters { get; init; }

    /// <summary>Sampled elevation value, or <c>null</c> for NoData.</summary>
    [JsonPropertyName("elevation")]
    public double? Elevation { get; init; }

    /// <summary>Whether this sample was NoData.</summary>
    [JsonPropertyName("noData")]
    public bool NoData { get; init; }
}

/// <summary>Provenance metadata for the raster source(s) sampled by an elevation query.</summary>
public sealed record ElevationSourceMetadata
{
    /// <summary>Identifiers of source rasters contributing to the response.</summary>
    [JsonPropertyName("rasterIds")]
    public IReadOnlyList<long> RasterIds { get; init; } = [];

    /// <summary>Count of source rasters.</summary>
    [JsonPropertyName("rasterCount")]
    public int RasterCount { get; init; }

    /// <summary>Source raster SRID, when known.</summary>
    [JsonPropertyName("sourceSrid")]
    public int? SourceSrid { get; init; }

    /// <summary>Source CRS string (e.g. <c>EPSG:4326</c>).</summary>
    [JsonPropertyName("sourceCrs")]
    public string? SourceCrs { get; init; }

    /// <summary>Raster pixel type name.</summary>
    [JsonPropertyName("pixelType")]
    public string? PixelType { get; init; }

    /// <summary>Declared NoData sentinel value.</summary>
    [JsonPropertyName("noDataValue")]
    public double? NoDataValue { get; init; }

    /// <summary>Declared vertical unit.</summary>
    [JsonPropertyName("verticalUnit")]
    public string? VerticalUnit { get; init; }

    /// <summary>Declared vertical datum.</summary>
    [JsonPropertyName("verticalDatum")]
    public string? VerticalDatum { get; init; }

    /// <summary>Vertical unit assumption note when no unit is declared.</summary>
    [JsonPropertyName("verticalUnitAssumption")]
    public string? VerticalUnitAssumption { get; init; }

    /// <summary>Band index sampled (1-based).</summary>
    [JsonPropertyName("band")]
    public int Band { get; init; } = 1;
}
