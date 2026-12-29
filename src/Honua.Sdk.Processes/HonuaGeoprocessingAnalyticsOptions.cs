// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Typed request for spatial join operations (<c>analytics.spatial-join</c> or <c>analytics.spatial-join-managed</c>).</summary>
public sealed record HonuaSpatialJoinRequest
{
    /// <summary>Join (reference) layer matched against the target layer.</summary>
    public required HonuaLayerReference JoinLayer { get; init; }

    /// <summary>Optional spatial predicate (<c>intersects</c>, <c>contains</c>, <c>within</c>, or catalog-only <c>dwithin</c>).</summary>
    public string? Predicate { get; init; }

    /// <summary>Optional distance threshold in meters for catalog <c>dwithin</c> spatial joins.</summary>
    public double? Distance { get; init; }

    /// <summary>Optional SQL filter on the join layer of a catalog spatial join, combined by AND with the filters on that layer.</summary>
    public string? JoinWhere { get; init; }

    /// <summary>Optional join-layer field names carried onto target features for catalog spatial joins.</summary>
    public IReadOnlyList<string>? CarryFields { get; init; }

    /// <summary>Optional GeoServices statistics JSON payload for catalog spatial joins.</summary>
    public string? OutStatistics { get; init; }

    /// <summary>Optional <c>field:stat</c> aggregate specifications (count, sum, mean, min, max) for managed spatial joins.</summary>
    public IReadOnlyList<string>? Statistics { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for summary statistics (<c>statistics.summarize</c>).</summary>
public sealed record HonuaSummarizeOptions
{
    /// <summary>Optional attribute column names to group summary rows by.</summary>
    public IReadOnlyList<string>? CaseFields { get; init; }

    /// <summary>Optional <c>field:stat</c> aggregate specifications (count, sum, mean, min, max, stddev).</summary>
    public IReadOnlyList<string>? Statistics { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for nearest-feature distance analysis (<c>proximity.near</c>).</summary>
public sealed record HonuaNearRequest
{
    /// <summary>Near (reference) layer searched for each input feature's closest neighbor.</summary>
    public required HonuaLayerReference NearLayer { get; init; }

    /// <summary>Optional near-layer attribute name emitted as <c>NEAR_FID</c>.</summary>
    public string? NearIdField { get; init; }

    /// <summary>Optional maximum planar search distance in CRS units.</summary>
    public double? SearchRadius { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for managed spatial clustering (<c>analytics.cluster-managed</c>).</summary>
public sealed record HonuaClusterOptions
{
    /// <summary>Clustering algorithm (<c>dbscan</c> or <c>kmeans</c>); defaults to <c>dbscan</c>.</summary>
    public string Algorithm { get; init; } = "dbscan";

    /// <summary>Maximum neighbor distance in CRS units; required and positive when <see cref="Algorithm"/> is <c>dbscan</c>.</summary>
    public double? Eps { get; init; }

    /// <summary>Minimum cluster size (>= 1); required when <see cref="Algorithm"/> is <c>dbscan</c>.</summary>
    public int? MinPoints { get; init; }

    /// <summary>Number of clusters (>= 1); required when <see cref="Algorithm"/> is <c>kmeans</c>.</summary>
    public int? K { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for managed density binning (<c>analytics.density-managed</c>).</summary>
public sealed record HonuaDensityOptions
{
    /// <summary>Grid cell size in CRS units; must be a positive finite number.</summary>
    public required double CellSize { get; init; }

    /// <summary>Binning grid mode (<c>hex</c> or <c>square</c>); defaults to <c>hex</c>.</summary>
    public string Mode { get; init; } = "hex";

    /// <summary>Optional numeric attribute name summed per cell as <c>SUM_&lt;weightField&gt;</c>.</summary>
    public string? WeightField { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for managed Getis-Ord Gi* hot spot analysis (<c>analytics.hotspot-managed</c>).</summary>
public sealed record HonuaHotspotOptions
{
    /// <summary>Numeric attribute name analyzed for spatial hot/cold clustering.</summary>
    public required string Field { get; init; }

    /// <summary>Fixed Euclidean neighbor distance band in CRS units; must be a positive finite number.</summary>
    public required double DistanceBand { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
