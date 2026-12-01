// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

/// <summary>Typed request for raster zonal statistics (<c>raster.zonal-statistics</c>).</summary>
public sealed record HonuaZonalStatisticsRequest
{
    /// <summary>Inline GeoJSON FeatureCollection of polygonal zones.</summary>
    public required HonuaLayerReference Zones { get; init; }

    /// <summary>Optional reserved catalog zones layer identifier.</summary>
    public int? ZonesLayerId { get; init; }

    /// <summary>Optional 1-based raster band index; defaults server-side to 1.</summary>
    public int? Band { get; init; }

    /// <summary>Optional statistic names (<c>count</c>, <c>sum</c>, <c>mean</c>, <c>min</c>, <c>max</c>, <c>stddev</c>, <c>variance</c>).</summary>
    public IReadOnlyList<string>? Statistics { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for raster map algebra (<c>raster.map-algebra</c>).</summary>
public sealed record HonuaMapAlgebraRequest
{
    /// <summary>One to 26 inline GeoTIFF rasters bound to band variables <c>A</c> through <c>Z</c>.</summary>
    public required IReadOnlyList<HonuaRasterReference> Sources { get; init; }

    /// <summary>Allow-listed map-algebra expression over band variables (for example <c>(A-B)/(A+B)</c>).</summary>
    public required string Expression { get; init; }

    /// <summary>Optional GDAL output data type (<c>Byte</c>, <c>Int16</c>, <c>UInt16</c>, <c>Int32</c>, <c>UInt32</c>, <c>Float32</c>, <c>Float64</c>).</summary>
    public string? DataType { get; init; }

    /// <summary>Optional output NoData value tagged on the result band.</summary>
    public double? NoData { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed request for spectral index computation (<c>raster.spectral-index</c>).</summary>
public sealed record HonuaSpectralIndexRequest
{
    /// <summary>Spectral index preset (<c>NDVI</c>, <c>NDWI</c>, <c>NDBI</c>, <c>SAVI</c>, or <c>EVI</c>).</summary>
    public required string Index { get; init; }

    /// <summary>Red-band inline GeoTIFF raster; required for NDVI, SAVI, and EVI.</summary>
    public HonuaRasterReference? Red { get; init; }

    /// <summary>Near-infrared-band inline GeoTIFF raster; required for NDVI, NDWI, NDBI, SAVI, and EVI.</summary>
    public HonuaRasterReference? Nir { get; init; }

    /// <summary>Green-band inline GeoTIFF raster; required for NDWI.</summary>
    public HonuaRasterReference? Green { get; init; }

    /// <summary>Short-wave-infrared-band inline GeoTIFF raster; required for NDBI.</summary>
    public HonuaRasterReference? Swir { get; init; }

    /// <summary>Blue-band inline GeoTIFF raster; required for EVI.</summary>
    public HonuaRasterReference? Blue { get; init; }

    /// <summary>Optional SAVI soil-adjustment factor (<c>L</c>) in the closed range [0, 1].</summary>
    public double? SoilFactor { get; init; }

    /// <summary>Optional output NoData value tagged on the index band.</summary>
    public double? NoData { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for terrain viewshed analysis (<c>surface.viewshed</c>).</summary>
public sealed record HonuaViewshedOptions
{
    /// <summary>Observer X coordinate in the DEM's georeferenced units.</summary>
    public required double ObserverX { get; init; }

    /// <summary>Observer Y coordinate in the DEM's georeferenced units.</summary>
    public required double ObserverY { get; init; }

    /// <summary>Optional observer height above the surface (>= 0); defaults server-side to 2.</summary>
    public double? ObserverHeight { get; init; }

    /// <summary>Optional target height above the surface (>= 0); defaults server-side to 0.</summary>
    public double? TargetHeight { get; init; }

    /// <summary>Optional maximum visibility distance in georeferenced units (> 0).</summary>
    public double? MaxDistance { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for terrain slope analysis (<c>surface.slope</c>).</summary>
public sealed record HonuaSlopeOptions
{
    /// <summary>Optional slope units (<c>degrees</c> or <c>percent</c>); defaults server-side to <c>degrees</c>.</summary>
    public string? Units { get; init; }

    /// <summary>Optional vertical-to-horizontal scale factor (> 0); defaults server-side to 1.0.</summary>
    public double? ZFactor { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}

/// <summary>Typed options for elevation contour line generation (<c>surface.contour</c>).</summary>
public sealed record HonuaContourOptions
{
    /// <summary>Contour interval in the DEM's elevation units; must be a positive finite number.</summary>
    public required double Interval { get; init; }

    /// <summary>Optional base elevation offset relative to which intervals are interpreted.</summary>
    public double? BaseElevation { get; init; }

    /// <summary>Optional execution timeout, polling, and idempotency settings.</summary>
    public HonuaGeoprocessingExecutionOptions? Execution { get; init; }
}
