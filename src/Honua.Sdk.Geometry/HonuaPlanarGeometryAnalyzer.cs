// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Distance;
using NetTopologySuite.Simplify;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry;

/// <summary>
/// NTS-backed planar geometry analysis helpers.
/// </summary>
public static class HonuaPlanarGeometryAnalyzer
{
    /// <summary>
    /// Measures the planar distance between two geometries.
    /// </summary>
    public static double MeasureDistance(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedFirst, preparedSecond) = PrepareBinary(first, second, options, requirePlanarMeasurement: true);
        return preparedFirst.Distance(preparedSecond);
    }

    /// <summary>
    /// Measures the planar length of a geometry.
    /// </summary>
    public static double MeasureLength(
        NtsGeometry geometry,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: true);
        return prepared.Length;
    }

    /// <summary>
    /// Measures the planar area of a geometry.
    /// </summary>
    public static double MeasureArea(
        NtsGeometry geometry,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: true);
        return prepared.Area;
    }

    /// <summary>
    /// Gets the planar centroid of a geometry.
    /// </summary>
    public static Point GetCentroid(
        NtsGeometry geometry,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: false);
        return prepared.Centroid;
    }

    /// <summary>
    /// Buffers a geometry with the NTS planar buffer operation.
    /// </summary>
    public static NtsGeometry Buffer(
        NtsGeometry geometry,
        double distance,
        PlanarGeometryAnalysisOptions? options = null)
    {
        AnalysisProjection.EnsureFinite(distance, nameof(distance));
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: true);
        return prepared.Buffer(distance);
    }

    /// <summary>
    /// Simplifies a geometry with NTS topology-preserving simplification.
    /// </summary>
    public static NtsGeometry Simplify(
        NtsGeometry geometry,
        double distanceTolerance,
        PlanarGeometryAnalysisOptions? options = null)
    {
        AnalysisProjection.EnsureFinite(distanceTolerance, nameof(distanceTolerance));
        ArgumentOutOfRangeException.ThrowIfNegative(distanceTolerance);
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: true);
        return TopologyPreservingSimplifier.Simplify(prepared, distanceTolerance);
    }

    /// <summary>
    /// Intersects two geometries with the NTS planar overlay operation.
    /// </summary>
    public static NtsGeometry Intersect(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedFirst, preparedSecond) = PrepareBinary(first, second, options, requirePlanarMeasurement: false);
        return preparedFirst.Intersection(preparedSecond);
    }

    /// <summary>
    /// Determines whether one geometry contains another in planar coordinates.
    /// </summary>
    public static bool Contains(
        NtsGeometry container,
        NtsGeometry candidate,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedContainer, preparedCandidate) = PrepareBinary(
            container,
            candidate,
            options,
            requirePlanarMeasurement: false);
        return preparedContainer.Contains(preparedCandidate);
    }

    /// <summary>
    /// Determines whether one geometry covers another in planar coordinates.
    /// </summary>
    public static bool Covers(
        NtsGeometry container,
        NtsGeometry candidate,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedContainer, preparedCandidate) = PrepareBinary(
            container,
            candidate,
            options,
            requirePlanarMeasurement: false);
        return preparedContainer.Covers(preparedCandidate);
    }

    /// <summary>
    /// Determines whether two geometries intersect in planar coordinates.
    /// </summary>
    public static bool Intersects(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedFirst, preparedSecond) = PrepareBinary(first, second, options, requirePlanarMeasurement: false);
        return preparedFirst.Intersects(preparedSecond);
    }

    /// <summary>
    /// Determines whether two geometries overlap in planar coordinates.
    /// </summary>
    public static bool Overlaps(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedFirst, preparedSecond) = PrepareBinary(first, second, options, requirePlanarMeasurement: false);
        return preparedFirst.Overlaps(preparedSecond);
    }

    /// <summary>
    /// Gets the envelope of a geometry.
    /// </summary>
    public static Envelope GetEnvelope(
        NtsGeometry geometry,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: false);
        return new Envelope(prepared.EnvelopeInternal);
    }

    /// <summary>
    /// Gets the envelope geometry of a geometry.
    /// </summary>
    public static NtsGeometry GetEnvelopeGeometry(
        NtsGeometry geometry,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var prepared = PrepareUnary(geometry, options, requirePlanarMeasurement: false);
        return prepared.Envelope;
    }

    /// <summary>
    /// Finds the nearest points between two geometries.
    /// </summary>
    public static NearestGeometryPointPair FindNearestPoints(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedFirst, preparedSecond) = PrepareBinary(first, second, options, requirePlanarMeasurement: true);
        AnalysisProjection.EnsureNotEmpty(preparedFirst, nameof(first));
        AnalysisProjection.EnsureNotEmpty(preparedSecond, nameof(second));

        var coordinates = DistanceOp.NearestPoints(preparedFirst, preparedSecond);
        var firstPoint = preparedFirst.Factory.CreatePoint(coordinates[0].Copy());
        var secondPoint = preparedSecond.Factory.CreatePoint(coordinates[1].Copy());

        return new NearestGeometryPointPair
        {
            FirstPoint = firstPoint,
            SecondPoint = secondPoint,
            Distance = firstPoint.Distance(secondPoint)
        };
    }

    /// <summary>
    /// Finds the nearest vertex in a geometry to a target geometry.
    /// </summary>
    public static NearestGeometryVertex FindNearestVertex(
        NtsGeometry geometry,
        NtsGeometry target,
        PlanarGeometryAnalysisOptions? options = null)
    {
        var (preparedGeometry, preparedTarget) = PrepareBinary(geometry, target, options, requirePlanarMeasurement: true);
        AnalysisProjection.EnsureNotEmpty(preparedGeometry, nameof(geometry));
        AnalysisProjection.EnsureNotEmpty(preparedTarget, nameof(target));

        var coordinates = preparedGeometry.Coordinates;
        if (coordinates.Length == 0)
        {
            throw new ArgumentException("Geometry does not contain any coordinates.", nameof(geometry));
        }

        var nearestIndex = 0;
        var nearestPoint = preparedGeometry.Factory.CreatePoint(coordinates[0].Copy());
        var nearestDistance = nearestPoint.Distance(preparedTarget);

        for (var index = 1; index < coordinates.Length; index++)
        {
            var point = preparedGeometry.Factory.CreatePoint(coordinates[index].Copy());
            var distance = point.Distance(preparedTarget);
            if (distance < nearestDistance)
            {
                nearestIndex = index;
                nearestPoint = point;
                nearestDistance = distance;
            }
        }

        return new NearestGeometryVertex
        {
            Vertex = nearestPoint,
            CoordinateIndex = nearestIndex,
            Distance = nearestDistance
        };
    }

    private static NtsGeometry PrepareUnary(
        NtsGeometry geometry,
        PlanarGeometryAnalysisOptions? options,
        bool requirePlanarMeasurement)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var prepared = AnalysisProjection.Project(geometry, options);
        if (requirePlanarMeasurement)
        {
            AnalysisProjection.EnsurePlanarMeasurementAllowed(prepared, options);
        }

        return WithFactoryOfItsCrs(prepared);
    }

    // A geometry that is computed from another one takes the SRID of its factory.
    private static NtsGeometry WithFactoryOfItsCrs(NtsGeometry geometry)
        => geometry.SRID == geometry.Factory.SRID
            ? geometry
            : geometry.Factory.WithSRID(geometry.SRID).CreateGeometry(geometry);

    private static (NtsGeometry First, NtsGeometry Second) PrepareBinary(
        NtsGeometry first,
        NtsGeometry second,
        PlanarGeometryAnalysisOptions? options,
        bool requirePlanarMeasurement)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        AnalysisProjection.EnsureSameCrs(first, second, options);

        return (
            PrepareUnary(first, options, requirePlanarMeasurement),
            PrepareUnary(second, options, requirePlanarMeasurement));
    }
}
