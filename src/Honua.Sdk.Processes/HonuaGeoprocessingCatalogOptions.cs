// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Typed options for catalog spatial clustering (<c>analytics.cluster</c>).</summary>
public sealed record HonuaCatalogClusterOptions
{
    /// <summary>Clustering algorithm (<c>dbscan</c> or <c>kmeans</c>); defaults to <c>dbscan</c>.</summary>
    public string Algorithm { get; init; } = "dbscan";

    /// <summary>Maximum neighbor distance in meters; required and positive when <see cref="Algorithm"/> is <c>dbscan</c>.</summary>
    public double? Eps { get; init; }

    /// <summary>Minimum cluster size (&gt;= 1); required when <see cref="Algorithm"/> is <c>dbscan</c>.</summary>
    public int? MinPoints { get; init; }

    /// <summary>Number of clusters (&gt;= 1); required when <see cref="Algorithm"/> is <c>kmeans</c>.</summary>
    public int? K { get; init; }

    /// <summary>Whether to return a convex hull polygon per cluster instead of labeled points.</summary>
    public bool ReturnHullPerCluster { get; init; }

    /// <summary>Optional GeoServices statistics payload aggregated per cluster; requires <see cref="ReturnHullPerCluster"/> to be <see langword="true"/>.</summary>
    public string? OutStatistics { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for catalog density binning (<c>analytics.density</c>).</summary>
public sealed record HonuaCatalogDensityOptions
{
    /// <summary>Grid cell size in meters; must be a positive finite number.</summary>
    public required double CellSize { get; init; }

    /// <summary>Binning grid mode (<c>hex</c> or <c>square</c>); defaults to <c>hex</c>.</summary>
    public string Mode { get; init; } = "hex";

    /// <summary>Optional numeric attribute name summed per cell instead of feature counts.</summary>
    public string? WeightField { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for asynchronous batch feature enrichment (<c>enrichment.enrich</c>).</summary>
public sealed record HonuaEnrichProcessOptions
{
    /// <summary>Identifier (slug or config key) of the enrichment dataset.</summary>
    public required string DatasetId { get; init; }

    /// <summary>Optional enrichment method (<c>intersects</c>, <c>point-in-polygon</c>, <c>within</c>, <c>within-distance</c>, or <c>nearest-neighbor</c>).</summary>
    public string? Method { get; init; }

    /// <summary>Optional raw spatial predicate override (<c>intersects</c>, <c>contains</c>, <c>within</c>, or <c>dwithin</c>).</summary>
    public string? Predicate { get; init; }

    /// <summary>Optional within-distance threshold in meters on the WGS 84 ellipsoid.</summary>
    public double? Distance { get; init; }

    /// <summary>Optional dataset attribute names carried onto each enriched feature.</summary>
    public IReadOnlyList<string>? OutputFields { get; init; }

    /// <summary>Optional <c>field:stat</c> aggregates (count, sum, mean, min, max, stddev) computed over matched features.</summary>
    public IReadOnlyList<string>? Aggregates { get; init; }

    /// <summary>Optional bounding-box filter as <c>minx,miny,maxx,maxy</c> in EPSG:4326; valid only for catalog layers.</summary>
    public IReadOnlyList<double>? Bbox { get; init; }

    /// <summary>Optional per-layer feature cap (1 to 1,000,000).</summary>
    public int? MaxInputFeatures { get; init; }

    /// <summary>Optional cumulative ceiling on carried match values (&gt;= 1).</summary>
    public int? MaxCarriedMatchValues { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for geometry interchange format conversion (<c>conversion.geometry-format</c>).</summary>
public sealed record HonuaGeometryFormatOptions
{
    /// <summary>Base64-encoded WKB or PostGIS EWKB input geometry.</summary>
    public required string GeometryWkbBase64 { get; init; }

    /// <summary>Target geometry encoding (<c>wkt</c>, <c>geojson</c>, <c>wkb</c>, or <c>ewkt</c>).</summary>
    public required string Target { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for feature-layer reprojection (<c>conversion.feature-project</c>).</summary>
public sealed record HonuaFeatureProjectOptions
{
    /// <summary>Target spatial reference identifier (positive integer SRID).</summary>
    public required int TargetSrid { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
