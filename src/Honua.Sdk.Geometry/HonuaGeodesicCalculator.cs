// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry;

/// <summary>Local WGS84 ellipsoidal geodesic distance, length, and area measurements without a server round-trip.</summary>
public static class HonuaGeodesicCalculator
{
    private const double SemiMajorAxis = 6_378_137.0;
    private const double Flattening = 1.0 / 298.257223563;
    private const double SemiMinorAxis = SemiMajorAxis * (1.0 - Flattening);
    private const double EccentricitySquared = (2.0 * Flattening) - (Flattening * Flattening);
    private const double AuthalicRadius = 6_371_007.180918475;
    private const double DegToRad = Math.PI / 180.0;
    private const double ConvergenceTolerance = 1e-12;
    private const int MaxVincentyIterations = 200;

    /// <summary>Returns the WGS84 ellipsoidal distance in meters between two geographic (lon, lat) coordinates, falling back to spherical great-circle distance for nearly-antipodal pairs.</summary>
    public static double DistanceMeters(Coordinate from, Coordinate to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ValidateLonLat(from);
        ValidateLonLat(to);

        var lon1 = from.X * DegToRad;
        var lat1 = from.Y * DegToRad;
        var lon2 = to.X * DegToRad;
        var lat2 = to.Y * DegToRad;
        var deltaLon = WrapDeltaRadians(lon2 - lon1);
        if (Math.Abs(lat1 - lat2) < 1e-15 && Math.Abs(deltaLon) < 1e-15)
        {
            return 0.0;
        }

        return TryVincentyInverse(lat1, lat2, deltaLon) ?? GreatCircleDistanceMeters(lat1, lat2, deltaLon);
    }

    /// <summary>Returns the total WGS84 geodesic length in meters of a linear, polygonal, or collection geometry.</summary>
    public static double MeasureLengthMeters(NtsGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        EnsureGeographicSrid(geometry.SRID);
        return geometry.IsEmpty ? 0.0 : SumLengths(geometry);
    }

    /// <summary>Returns the WGS84 ellipsoidal area in square meters of a polygonal or collection geometry.</summary>
    public static double MeasureAreaSquareMeters(NtsGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        EnsureGeographicSrid(geometry.SRID);
        return geometry.IsEmpty ? 0.0 : SumAreas(geometry);
    }

    private static double? TryVincentyInverse(double lat1, double lat2, double deltaLon)
    {
        var u1 = Math.Atan((1.0 - Flattening) * Math.Tan(lat1));
        var u2 = Math.Atan((1.0 - Flattening) * Math.Tan(lat2));
        var (sinU1, cosU1) = Math.SinCos(u1);
        var (sinU2, cosU2) = Math.SinCos(u2);

        var lambda = deltaLon;
        double sinSigma = 0, cosSigma = 0, sigma = 0, cosSqAlpha = 0, cos2SigmaM = 0;
        for (var i = 0; i < MaxVincentyIterations; i++)
        {
            var (sinLambda, cosLambda) = Math.SinCos(lambda);
            var term1 = cosU2 * sinLambda;
            var term2 = (cosU1 * sinU2) - (sinU1 * cosU2 * cosLambda);
            sinSigma = Math.Sqrt((term1 * term1) + (term2 * term2));
            cosSigma = (sinU1 * sinU2) + (cosU1 * cosU2 * cosLambda);
            if (Math.Abs(sinSigma) < 1e-15)
            {
                return cosSigma > 0.0 ? 0.0 : null;
            }
            sigma = Math.Atan2(sinSigma, cosSigma);
            var sinAlpha = cosU1 * cosU2 * sinLambda / sinSigma;
            cosSqAlpha = 1.0 - (sinAlpha * sinAlpha);
            cos2SigmaM = Math.Abs(cosSqAlpha) < 1e-15 ? 0.0 : cosSigma - (2.0 * sinU1 * sinU2 / cosSqAlpha);
            var c = Flattening / 16.0 * cosSqAlpha * (4.0 + (Flattening * (4.0 - (3.0 * cosSqAlpha))));
            var prev = lambda;
            lambda = deltaLon + ((1.0 - c) * Flattening * sinAlpha *
                (sigma + (c * sinSigma * (cos2SigmaM + (c * cosSigma * (-1.0 + (2.0 * cos2SigmaM * cos2SigmaM)))))));
            if (Math.Abs(lambda - prev) < ConvergenceTolerance)
            {
                return ComputeVincentyArc(new VincentyState(cosSqAlpha, sinSigma, cosSigma, sigma, cos2SigmaM));
            }
        }

        return null;
    }

    private readonly record struct VincentyState(
        double CosSqAlpha, double SinSigma, double CosSigma, double Sigma, double Cos2SigmaM);

    private static double ComputeVincentyArc(VincentyState state)
    {
        var uSq = state.CosSqAlpha * ((SemiMajorAxis * SemiMajorAxis) - (SemiMinorAxis * SemiMinorAxis)) / (SemiMinorAxis * SemiMinorAxis);
        var a = 1.0 + (uSq / 16384.0 * (4096.0 + (uSq * (-768.0 + (uSq * (320.0 - (175.0 * uSq)))))));
        var b = uSq / 1024.0 * (256.0 + (uSq * (-128.0 + (uSq * (74.0 - (47.0 * uSq))))));
        var deltaSigma = b * state.SinSigma * (state.Cos2SigmaM + (b / 4.0 *
            ((state.CosSigma * (-1.0 + (2.0 * state.Cos2SigmaM * state.Cos2SigmaM))) -
            (b / 6.0 * state.Cos2SigmaM * (-3.0 + (4.0 * state.SinSigma * state.SinSigma)) * (-3.0 + (4.0 * state.Cos2SigmaM * state.Cos2SigmaM))))));
        return SemiMinorAxis * a * (state.Sigma - deltaSigma);
    }

    private static double GreatCircleDistanceMeters(double lat1, double lat2, double deltaLon)
    {
        var (sinDLat, _) = Math.SinCos((lat2 - lat1) / 2.0);
        var (sinDLon, _) = Math.SinCos(deltaLon / 2.0);
        var h = (sinDLat * sinDLat) + (Math.Cos(lat1) * Math.Cos(lat2) * sinDLon * sinDLon);
        return 2.0 * AuthalicRadius * Math.Asin(Math.Min(1.0, Math.Sqrt(h)));
    }

    private static double SumLengths(NtsGeometry geometry) => geometry switch
    {
        LineString line => RingLengthMeters(line.CoordinateSequence),
        Polygon polygon => RingLengthMeters(polygon.ExteriorRing.CoordinateSequence) +
            polygon.InteriorRings.Sum(ring => RingLengthMeters(ring.CoordinateSequence)),
        GeometryCollection collection => collection.Geometries.Sum(SumLengths),
        _ => 0.0,
    };

    private static double RingLengthMeters(CoordinateSequence sequence)
    {
        var total = 0.0;
        for (var i = 1; i < sequence.Count; i++)
        {
            total += DistanceMeters(sequence.GetCoordinate(i - 1), sequence.GetCoordinate(i));
        }

        return total;
    }

    private static double SumAreas(NtsGeometry geometry) => geometry switch
    {
        Polygon polygon => Math.Max(0.0,
            RingAreaSquareMeters(polygon.ExteriorRing.CoordinateSequence) -
            polygon.InteriorRings.Sum(ring => RingAreaSquareMeters(ring.CoordinateSequence))),
        GeometryCollection collection => collection.Geometries.Sum(SumAreas),
        _ => 0.0,
    };

    // Integrates the authalic latitude projection across each edge (exact for WGS84 authalic area).
    private static double RingAreaSquareMeters(CoordinateSequence sequence)
    {
        if (sequence.Count < 4)
        {
            return 0.0;
        }

        var sum = 0.0;
        var count = sequence.Count;
        for (var i = 0; i < count; i++)
        {
            var p1 = sequence.GetCoordinate(i);
            var p2 = sequence.GetCoordinate((i + 1) % count);
            ValidateLonLat(p1);
            ValidateLonLat(p2);
            var dLon = WrapDeltaRadians((p2.X - p1.X) * DegToRad);
            sum += dLon * (ToAuthalicSine(p1.Y * DegToRad) + ToAuthalicSine(p2.Y * DegToRad));
        }

        return Math.Abs(sum) * AuthalicRadius * AuthalicRadius / 2.0;
    }

    private static double ToAuthalicSine(double latRad)
    {
        var e = Math.Sqrt(EccentricitySquared);
        var sinLat = Math.Sin(latRad);
        var eSin = e * sinLat;
        var q = (1.0 - EccentricitySquared) *
            ((sinLat / (1.0 - (eSin * eSin))) - ((1.0 / (2.0 * e)) * Math.Log((1.0 - eSin) / (1.0 + eSin))));
        var qp = (1.0 - EccentricitySquared) *
            ((1.0 / (1.0 - EccentricitySquared)) - ((1.0 / (2.0 * e)) * Math.Log((1.0 - e) / (1.0 + e))));
        return q / qp;
    }

    private static double WrapDeltaRadians(double delta)
    {
        if (delta > Math.PI)
        {
            return delta - (2.0 * Math.PI);
        }

        return delta < -Math.PI ? delta + (2.0 * Math.PI) : delta;
    }

    private static void ValidateLonLat(Coordinate coordinate)
    {
        if (!double.IsFinite(coordinate.X) || !double.IsFinite(coordinate.Y))
        {
            throw new ArgumentException("Geodesic coordinates must be finite.", nameof(coordinate));
        }

        if (coordinate.X is < -180.0 or > 180.0 || coordinate.Y is < -90.0 or > 90.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(coordinate),
                $"Geographic coordinate ({coordinate.X}, {coordinate.Y}) is outside lon [-180, 180] and lat [-90, 90].");
        }
    }

    private static void EnsureGeographicSrid(int srid)
    {
        if (srid == 0 || srid == 4326)
        {
            return;
        }

        var reference = HonuaSpatialReference.FromWkid(srid);
        if (!reference.IsGeographic)
        {
            throw new ArgumentException(
                $"Geodesic measurement requires geographic WGS84 coordinates, not projected SRID {srid}.",
                nameof(srid));
        }
    }
}
