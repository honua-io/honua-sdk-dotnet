// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Typed options for topology-preserving layer simplification (<c>generalization.simplify-layer</c>).</summary>
public sealed record HonuaSimplifyLayerOptions
{
    /// <summary>Simplification tolerance in layer CRS units (must be positive).</summary>
    public required double Tolerance { get; init; }

    /// <summary>Optional topology-preservation flag; defaults server-side to <c>true</c>.</summary>
    public bool? PreserveTopology { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for raster Euclidean distance and allocation (<c>proximity.euclidean-distance</c>, <c>proximity.euclidean-allocation</c>).</summary>
public sealed record HonuaEuclideanProximityOptions
{
    /// <summary>Optional maximum distance threshold (must be positive when supplied).</summary>
    public double? MaxDistance { get; init; }

    /// <summary>Optional distance units (<c>GEO</c> or <c>PIXEL</c>); defaults server-side to <c>GEO</c>.</summary>
    public string? DistUnits { get; init; }

    /// <summary>Optional integer pixel values treated as target/source features.</summary>
    public IReadOnlyList<int>? TargetValues { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for IDW point interpolation (<c>raster.interpolate-idw</c>).</summary>
public sealed record HonuaIdwInterpolationOptions
{
    /// <summary>Optional attribute field holding values to interpolate (defaults to Z coordinate).</summary>
    public string? ZField { get; init; }

    /// <summary>Optional inverse-distance exponent (positive); defaults server-side to <c>2.0</c>.</summary>
    public double? Power { get; init; }

    /// <summary>Optional smoothing factor (non-negative); defaults server-side to <c>0</c>.</summary>
    public double? Smoothing { get; init; }

    /// <summary>Optional search radius in georeferenced units (positive).</summary>
    public double? Radius { get; init; }

    /// <summary>Optional output raster width in pixels (paired with <see cref="Height"/>).</summary>
    public int? Width { get; init; }

    /// <summary>Optional output raster height in pixels (paired with <see cref="Width"/>).</summary>
    public int? Height { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for ordinary kriging point interpolation (<c>raster.interpolate-kriging</c>).</summary>
public sealed record HonuaKrigingInterpolationOptions
{
    /// <summary>Optional attribute field holding values to interpolate (defaults to Z coordinate).</summary>
    public string? ZField { get; init; }

    /// <summary>Optional semivariogram model (<c>spherical</c>, <c>exponential</c>, or <c>gaussian</c>).</summary>
    public string? Model { get; init; }

    /// <summary>Optional nugget semivariance (non-negative).</summary>
    public double? Nugget { get; init; }

    /// <summary>Optional total sill (positive and at least <see cref="Nugget"/>).</summary>
    public double? Sill { get; init; }

    /// <summary>Optional variogram range (positive).</summary>
    public double? Range { get; init; }

    /// <summary>Optional output raster SRID (defaults server-side to <c>4326</c>).</summary>
    public int? Srid { get; init; }

    /// <summary>Optional output raster width in pixels (paired with <see cref="Height"/>).</summary>
    public int? Width { get; init; }

    /// <summary>Optional output raster height in pixels (paired with <see cref="Width"/>).</summary>
    public int? Height { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for vectorizing a raster band (<c>conversion.polygonize</c>).</summary>
public sealed record HonuaPolygonizeOptions
{
    /// <summary>Optional 1-based raster band index; defaults server-side to <c>1</c>.</summary>
    public int? Band { get; init; }

    /// <summary>Optional pixel connectedness (<c>4</c> or <c>8</c>); defaults server-side to <c>4</c>.</summary>
    public int? Connectedness { get; init; }

    /// <summary>Optional output attribute field name; defaults server-side to <c>DN</c>.</summary>
    public string? FieldName { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for rasterizing vector features (<c>conversion.rasterize</c>).</summary>
public sealed record HonuaRasterizeOptions
{
    /// <summary>Optional fixed pixel value to burn (exclusive with <see cref="Attribute"/>).</summary>
    public double? BurnValue { get; init; }

    /// <summary>Optional numeric source attribute to burn (exclusive with <see cref="BurnValue"/>).</summary>
    public string? Attribute { get; init; }

    /// <summary>Optional output pixel size in CRS units (positive; alternative to <see cref="Width"/>/<see cref="Height"/>).</summary>
    public double? CellSize { get; init; }

    /// <summary>Optional output raster width in pixels (paired with <see cref="Height"/>).</summary>
    public int? Width { get; init; }

    /// <summary>Optional output raster height in pixels (paired with <see cref="Width"/>).</summary>
    public int? Height { get; init; }

    /// <summary>Optional output NoData value.</summary>
    public double? NoData { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for converting raster file format (<c>conversion.raster-format</c>).</summary>
public sealed record HonuaRasterFormatOptions
{
    /// <summary>Target raster format (<c>GTiff</c>, <c>PNG</c>, <c>JPEG</c>, or <c>COG</c>).</summary>
    public required string TargetFormat { get; init; }

    /// <summary>Optional format-specific compression hint.</summary>
    public string? Compression { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for delegated imagery inference (<c>imagery.classify</c>).</summary>
public sealed record HonuaImageryClassifyOptions
{
    /// <summary>Optional model reference forwarded to the inference backend.</summary>
    public string? Model { get; init; }

    /// <summary>Optional inference task (<c>classification</c>, <c>segmentation</c>, or <c>detection</c>).</summary>
    public string? Task { get; init; }

    /// <summary>Optional minimum confidence threshold in <c>[0, 1]</c>.</summary>
    public double? ConfidenceThreshold { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
