// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Typed options for partitioning an input layer via <c>overlay.split</c>.</summary>
public sealed record HonuaSplitOptions
{
    /// <summary>Optional split-zone polygon layer used to clip the input layer geometrically.</summary>
    public HonuaLayerReference? SplitLayer { get; init; }

    /// <summary>Attribute naming each partition; required when <see cref="SplitLayer"/> is omitted.</summary>
    public string? SplitField { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for generating a nearest-neighbor table via <c>proximity.near-table</c>.</summary>
public sealed record HonuaNearTableRequest
{
    /// <summary>Near (reference) layer searched for each input feature's closest neighbor.</summary>
    public required HonuaLayerReference NearLayer { get; init; }

    /// <summary>Optional input-layer attribute name emitted as <c>IN_FID</c>.</summary>
    public string? InputIdField { get; init; }

    /// <summary>Optional near-layer attribute name emitted as <c>NEAR_FID</c>.</summary>
    public string? NearIdField { get; init; }

    /// <summary>Optional maximum planar search distance in CRS units.</summary>
    public double? SearchRadius { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for whole-dataset descriptive statistics via <c>statistics.calculate</c>.</summary>
public sealed record HonuaCalculateStatisticsOptions
{
    /// <summary>One or more numeric attribute field names to summarize.</summary>
    public required IReadOnlyList<string> Fields { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for value-combination frequency counts via <c>statistics.frequency</c>.</summary>
public sealed record HonuaFrequencyOptions
{
    /// <summary>One or more attribute field names whose distinct combinations are counted.</summary>
    public required IReadOnlyList<string> FrequencyFields { get; init; }

    /// <summary>Optional numeric attribute field names summed per combination as <c>SUM_&lt;field&gt;</c>.</summary>
    public IReadOnlyList<string>? SummaryFields { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for 3x3 neighborhood surface tools (<c>surface.roughness</c>, <c>surface.rugosity-tpi</c>, <c>surface.rugosity-tri</c>).</summary>
public sealed record HonuaWindowedSurfaceOptions
{
    /// <summary>Optional neighborhood radius in pixels; currently only <c>1</c> is accepted by the server.</summary>
    public int? WindowRadius { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for clipping a raster to a WKB boundary via <c>raster.clip</c>.</summary>
public sealed record HonuaClipRasterOptions
{
    /// <summary>Base64-encoded WKB clip boundary geometry.</summary>
    public required string BoundaryWkbBase64 { get; init; }

    /// <summary>Optional SRID of the boundary geometry when it differs from the raster SRID.</summary>
    public int? BoundarySrid { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for reprojecting a raster to a target SRID via <c>raster.reproject</c>.</summary>
public sealed record HonuaReprojectRasterOptions
{
    /// <summary>Target spatial reference identifier (positive integer).</summary>
    public required int TargetSrid { get; init; }

    /// <summary>Optional resampling method (<c>nearestneighbor</c>, <c>bilinear</c>, <c>cubic</c>, or <c>lanczos</c>).</summary>
    public string? Resampling { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for remapping raster pixel values via <c>raster.reclassify</c>.</summary>
public sealed record HonuaReclassifyRasterOptions
{
    /// <summary>Semicolon-separated remap entries (<c>value:newValue</c> or <c>lo..hi:newValue</c>).</summary>
    public required string Remap { get; init; }

    /// <summary>Optional output value assigned to pixels matching no remap entry.</summary>
    public double? DefaultValue { get; init; }

    /// <summary>Optional output raster data type (<c>Byte</c>, <c>Int16</c>, <c>UInt16</c>, <c>Int32</c>, <c>UInt32</c>, <c>Float32</c>, or <c>Float64</c>).</summary>
    public string? DataType { get; init; }

    /// <summary>Optional output NoData value tagged on the result band.</summary>
    public double? NoData { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
