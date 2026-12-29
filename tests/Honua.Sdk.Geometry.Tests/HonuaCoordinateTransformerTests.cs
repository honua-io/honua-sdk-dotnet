// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public class HonuaCoordinateTransformerTests
{
    [Fact]
    public void TransformCoordinate_UsesProjNet()
    {
        var transformer = new HonuaCoordinateTransformer();
        var source = HonuaSpatialReference.Wgs84;
        var target = HonuaSpatialReference.WebMercator;

        var result = transformer.Transform(new Coordinate(-157.8583, 21.3069), source, target);

        Assert.InRange(result.X, -17_600_000, -17_500_000);
        Assert.InRange(result.Y, 2_400_000, 2_500_000);
    }

    [Fact]
    public void TransformGeometry_ReturnsGeometryCopyWithTargetSrid()
    {
        var transformer = new HonuaCoordinateTransformer();
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        var point = factory.CreatePoint(new Coordinate(-157.8583, 21.3069));

        var result = transformer.Transform(point, HonuaSpatialReference.Wgs84, HonuaSpatialReference.WebMercator);

        Assert.NotSame(point, result);
        Assert.Equal(3857, result.SRID);
        Assert.NotEqual(point.Coordinate.X, result.Coordinate.X);
    }

    [Theory]
    [InlineData(4326, 32604, -157.8583, 21.3069, 618417.090, 2356542.457)]
    [InlineData(4326, 32760, 178.4, -18.1, 648135.883, 7998188.441)]
    [InlineData(4258, 25832, 9.5, 50.25, 535647.295, 5566547.035)]
    [InlineData(4326, 25833, 11.2, 47.9, 216010.619, 5312178.145)]
    [InlineData(4269, 26904, -157.8583, 21.3069, 618417.090, 2356542.457)]
    public void Transform_ReadsUtmZonesByCode(int geographic, int utm, double longitude, double latitude, double easting, double northing)
    {
        var transformer = new HonuaCoordinateTransformer();
        var (source, target) = (HonuaSpatialReference.FromWkid(geographic), HonuaSpatialReference.FromWkid(utm));

        var projected = transformer.Transform(new Coordinate(longitude, latitude), source, target);
        var restored = transformer.Transform(projected, target, source);

        Assert.Equal(easting, projected.X, tolerance: 0.01);
        Assert.Equal(northing, projected.Y, tolerance: 0.01);
        Assert.Equal(longitude, restored.X, tolerance: 1e-7);
        Assert.Equal(latitude, restored.Y, tolerance: 1e-7);
    }

    [Theory]
    [InlineData(4283, 28356, 32756, 151.2093, -33.8688)]
    [InlineData(7844, 7856, 32756, 151.2093, -33.8688)]
    [InlineData(4674, 31983, 32723, -46.6333, -23.5505)]
    public void Transform_AdditionalSouthernUtmCodes_MatchWgs84UtmAndRoundTrip(
        int geographic, int utm, int wgs84Utm, double longitude, double latitude)
    {
        var transformer = new HonuaCoordinateTransformer();
        var (source, target) = (HonuaSpatialReference.FromWkid(geographic), HonuaSpatialReference.FromWkid(utm));
        var reference = transformer.Transform(
            new Coordinate(longitude, latitude), HonuaSpatialReference.Wgs84, HonuaSpatialReference.FromWkid(wgs84Utm));

        var projected = transformer.Transform(new Coordinate(longitude, latitude), source, target);
        var restored = transformer.Transform(projected, target, source);

        Assert.Equal(reference.X, projected.X, tolerance: 0.01);
        Assert.Equal(reference.Y, projected.Y, tolerance: 0.01);
        Assert.Equal(longitude, restored.X, tolerance: 1e-7);
        Assert.Equal(latitude, restored.Y, tolerance: 1e-7);
    }

    [Theory]
    [InlineData(4167, 174.7633, -36.8485)]
    [InlineData(4490, 116.4074, 39.9042)]
    [InlineData(4612, 139.6917, 35.6895)]
    [InlineData(6668, 139.6917, 35.6895)]
    public void Transform_AdditionalGrs80GeographicCodes_RoundTripWithWgs84(int code, double longitude, double latitude)
    {
        var transformer = new HonuaCoordinateTransformer();
        var target = HonuaSpatialReference.FromWkid(code);

        var converted = transformer.Transform(new Coordinate(longitude, latitude), HonuaSpatialReference.Wgs84, target);
        var restored = transformer.Transform(converted, target, HonuaSpatialReference.Wgs84);

        Assert.Equal(longitude, restored.X, tolerance: 1e-7);
        Assert.Equal(latitude, restored.Y, tolerance: 1e-7);
    }

    [Theory]
    [InlineData(32600)]
    [InlineData(32661)]
    [InlineData(32761)]
    [InlineData(25827)]
    [InlineData(26924)]
    public void CreateMathTransform_CodeBesideTheUtmZones_IsNotReadAsAZone(int code)
        => Assert.Throws<InvalidOperationException>(() => new HonuaCoordinateTransformer().CreateMathTransform(
            HonuaSpatialReference.Wgs84, HonuaSpatialReference.FromWkid(code)));

    [Fact]
    public void CreateMathTransform_UnsupportedDefaultEpsgReportsCatalogMiss()
    {
        var transformer = new HonuaCoordinateTransformer();

        var exception = Assert.Throws<InvalidOperationException>(() => transformer.CreateMathTransform(
            HonuaSpatialReference.Wgs84,
            HonuaSpatialReference.FromWkid(2193)));

        Assert.Equal("EPSG:2193 is not available in the ProjNET catalog.", exception.Message);
    }
}
