// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry;

// Projection and coordinate rules shared by planar measurement and geofence evaluation.
internal static class AnalysisProjection
{
    public static NtsGeometry Project(NtsGeometry geometry, PlanarGeometryAnalysisOptions? options)
    {
        if (options?.AnalysisSpatialReference is not { } target)
        {
            return geometry;
        }

        var source = ResolveSource(geometry, options)
            ?? throw new InvalidOperationException(
                "SourceSpatialReference or geometry SRID is required when AnalysisSpatialReference is supplied.");
        if (source.IsEquivalentTo(target))
        {
            return geometry;
        }

        var transformer = options.CoordinateTransformer ?? new HonuaCoordinateTransformer();
        return transformer.Transform(geometry, source, target);
    }

    public static void EnsureCompatibleKnownSrids(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options)
    {
        if (options?.AnalysisSpatialReference is not null ||
            first.SRID <= 0 ||
            second.SRID <= 0 ||
            HonuaSpatialReference.FromWkid(first.SRID).IsEquivalentTo(HonuaSpatialReference.FromWkid(second.SRID)))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Geometry SRIDs differ ({first.SRID} and {second.SRID}); supply an analysis spatial reference.");
    }

    public static bool IsMeasuredInDegrees(NtsGeometry geometry, PlanarGeometryAnalysisOptions? options)
        => (options?.AnalysisSpatialReference ?? ResolveSource(geometry, options))?.IsGeographic == true;

    public static void EnsurePlanarMeasurementAllowed(NtsGeometry geometry, PlanarGeometryAnalysisOptions? options)
    {
        if (options?.AllowGeographicMeasurements == true)
        {
            return;
        }

        var measured = options?.AnalysisSpatialReference ?? ResolveSource(geometry, options);
        if (measured?.IsGeographic == true)
        {
            throw new InvalidOperationException(
                $"Planar distances on {measured.CrsText} coordinates would be in degrees. Set AnalysisSpatialReference to a " +
                "projected CRS in metres, such as the UTM zone of the data (for example EPSG:26904), or set " +
                "AllowGeographicMeasurements to measure in degrees.");
        }
    }

    public static void EnsureNotEmpty(NtsGeometry geometry, string parameterName)
    {
        if (geometry.IsEmpty)
        {
            throw new ArgumentException("Geometry must not be empty.", parameterName);
        }
    }

    public static void EnsureFinite(double value, string parameterName)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(parameterName, value, "Value must be finite.");
        }
    }

    private static HonuaSpatialReference? ResolveSource(NtsGeometry geometry, PlanarGeometryAnalysisOptions? options)
        => options?.SourceSpatialReference
            ?? (geometry.SRID > 0 ? HonuaSpatialReference.FromWkid(geometry.SRID) : null);
}
