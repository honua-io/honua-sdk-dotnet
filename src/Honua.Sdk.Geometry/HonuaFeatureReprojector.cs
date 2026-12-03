// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Nts = NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry;

/// <summary>Reprojects NetTopologySuite query geometries locally when the requested output CRS differs from the returned one.</summary>
public sealed class HonuaFeatureReprojector
{
    private readonly HonuaCoordinateTransformer transformer;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaFeatureReprojector"/> class.
    /// </summary>
    public HonuaFeatureReprojector(HonuaCoordinateTransformer? transformer = null)
    {
        this.transformer = transformer ?? new HonuaCoordinateTransformer();
    }

    /// <summary>
    /// Reprojects a single geometry from its returned spatial reference to the requested output CRS.
    /// </summary>
    public Nts.Geometry Reproject(
        Nts.Geometry geometry,
        HonuaSpatialReference returnedSpatialReference,
        HonuaSpatialReference targetSpatialReference)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(returnedSpatialReference);
        ArgumentNullException.ThrowIfNull(targetSpatialReference);

        if (AreEquivalent(returnedSpatialReference, targetSpatialReference))
        {
            return geometry;
        }

        return transformer.Transform(geometry, returnedSpatialReference, targetSpatialReference);
    }

    /// <summary>
    /// Reprojects a sequence of geometries from their returned spatial reference to the requested CRS.
    /// </summary>
    public IReadOnlyList<Nts.Geometry?> Reproject(
        IEnumerable<Nts.Geometry?> geometries,
        HonuaSpatialReference returnedSpatialReference,
        HonuaSpatialReference targetSpatialReference)
    {
        ArgumentNullException.ThrowIfNull(geometries);
        ArgumentNullException.ThrowIfNull(returnedSpatialReference);
        ArgumentNullException.ThrowIfNull(targetSpatialReference);

        if (AreEquivalent(returnedSpatialReference, targetSpatialReference))
        {
            return geometries.ToList();
        }

        var transform = transformer.CreateMathTransform(returnedSpatialReference, targetSpatialReference);
        var targetWkid = targetSpatialReference.Wkid;

        var results = new List<Nts.Geometry?>();
        foreach (var geometry in geometries)
        {
            if (geometry is null)
            {
                results.Add(null);
                continue;
            }

            var copy = geometry.Copy();
            copy.Apply(new ReprojectingSequenceFilter(transform));
            if (targetWkid is int wkid)
            {
                copy.SRID = wkid;
            }

            results.Add(copy);
        }

        return results;
    }

    /// <summary>
    /// Determines whether a returned spatial reference already matches the requested output CRS,
    /// in which case no reprojection is required.
    /// </summary>
    public static bool AreEquivalent(
        HonuaSpatialReference? returnedSpatialReference,
        HonuaSpatialReference? targetSpatialReference)
    {
        if (returnedSpatialReference is null || targetSpatialReference is null)
        {
            return false;
        }

        if (returnedSpatialReference.Wkid is int sourceWkid &&
            targetSpatialReference.Wkid is int targetWkid)
        {
            return sourceWkid == targetWkid;
        }

        if (returnedSpatialReference.LatestWkid is int sourceLatest &&
            targetSpatialReference.LatestWkid is int targetLatest)
        {
            return sourceLatest == targetLatest;
        }

        if (!string.IsNullOrWhiteSpace(returnedSpatialReference.Wkt) &&
            !string.IsNullOrWhiteSpace(targetSpatialReference.Wkt))
        {
            return string.Equals(
                returnedSpatialReference.Wkt,
                targetSpatialReference.Wkt,
                StringComparison.Ordinal);
        }

        return string.Equals(
            returnedSpatialReference.Identifier,
            targetSpatialReference.Identifier,
            StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ReprojectingSequenceFilter(
        ProjNet.CoordinateSystems.Transformations.MathTransform mathTransform)
        : Nts.ICoordinateSequenceFilter
    {
        public bool Done => false;

        public bool GeometryChanged => true;

        public void Filter(Nts.CoordinateSequence seq, int i)
        {
            var (x, y) = mathTransform.Transform(seq.GetX(i), seq.GetY(i));
            seq.SetOrdinate(i, Nts.Ordinate.X, x);
            seq.SetOrdinate(i, Nts.Ordinate.Y, y);
        }
    }
}
