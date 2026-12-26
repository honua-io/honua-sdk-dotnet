// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Typed options for terrain aspect analysis (<c>surface.aspect</c>).</summary>
public sealed record HonuaAspectOptions
{
    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for terrain hillshade analysis (<c>surface.hillshade</c>).</summary>
public sealed record HonuaHillshadeOptions
{
    /// <summary>Optional illumination azimuth in degrees clockwise from north [0, 360]; defaults server-side to 315.</summary>
    public double? Azimuth { get; init; }

    /// <summary>Optional illumination altitude above the horizon in degrees [0, 90]; defaults server-side to 45.</summary>
    public double? Altitude { get; init; }

    /// <summary>Optional vertical-to-horizontal scale factor (> 0); defaults server-side to 1.0.</summary>
    public double? ZFactor { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for per-band raster statistics or histograms (<c>raster.statistics</c>, <c>raster.histogram</c>).</summary>
public sealed record HonuaRasterBandsOptions
{
    /// <summary>Optional 1-based band indices to analyze; when omitted, all bands are analyzed.</summary>
    public IReadOnlyList<int>? Bands { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for mosaicking two or more rasters (<c>raster.mosaic</c>).</summary>
public sealed record HonuaMosaicRequest
{
    /// <summary>Two or more inline GeoTIFF rasters to mosaic.</summary>
    public required IReadOnlyList<HonuaRasterReference> Sources { get; init; }

    /// <summary>Optional overlap operator (<c>first</c> or <c>last</c>); defaults server-side to <c>last</c>.</summary>
    public string? Operator { get; init; }

    /// <summary>Optional resampling method (<c>nearestneighbor</c>, <c>bilinear</c>, <c>cubic</c>, or <c>lanczos</c>).</summary>
    public string? Resampling { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for resampling a raster to a target cell size (<c>raster.resample</c>).</summary>
public sealed record HonuaResampleOptions
{
    /// <summary>Target horizontal pixel size in georeferenced units (> 0); also used vertically unless <see cref="CellSizeY"/> is set.</summary>
    public required double CellSize { get; init; }

    /// <summary>Optional distinct vertical pixel size in georeferenced units (> 0).</summary>
    public double? CellSizeY { get; init; }

    /// <summary>Optional resampling method (<c>nearestneighbor</c>, <c>bilinear</c>, <c>cubic</c>, or <c>lanczos</c>); defaults server-side to <c>bilinear</c>.</summary>
    public string? Resampling { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
