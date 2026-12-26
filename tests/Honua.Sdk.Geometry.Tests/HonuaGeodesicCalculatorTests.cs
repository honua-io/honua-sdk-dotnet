// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public sealed class HonuaGeodesicCalculatorTests
{
    private static readonly GeometryFactory Wgs84 = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    [Theory]
    [InlineData(0, 0, 1, 0, 111_319.49)]
    [InlineData(0, 0, 0, 1, 110_574.39)]
    [InlineData(0, 89, 0, 90, 111_693.86)]
    [InlineData(-0.1276, 51.5072, 2.3522, 48.8566, 343_896.89)]
    [InlineData(-74.0060, 40.7128, -0.1276, 51.5072, 5_585_253.77)]
    [InlineData(179.5, 0, -179.5, 0, 111_319.49)]
    public void DistanceMeters_MatchesWgs84ReferenceValues(
        double lon1, double lat1, double lon2, double lat2, double expectedMeters)
    {
        var actual = HonuaGeodesicCalculator.DistanceMeters(new Coordinate(lon1, lat1), new Coordinate(lon2, lat2));

        Assert.Equal(expectedMeters, actual, tolerance: 0.01);
    }

    [Fact]
    public void DistanceMeters_CoincidentIsZero_AndAntipodalConverges()
    {
        Assert.Equal(0.0, HonuaGeodesicCalculator.DistanceMeters(new Coordinate(12.3, 45.6), new Coordinate(12.3, 45.6)));

        var antipodal = HonuaGeodesicCalculator.DistanceMeters(new Coordinate(0, 0), new Coordinate(180, 0));
        Assert.InRange(antipodal, 20_000_000.0, 20_040_000.0);
    }

    [Fact]
    public void MeasureLengthMeters_SumsLineSegmentsAndHandlesPoints()
    {
        var line = Wgs84.CreateLineString([new Coordinate(0, 0), new Coordinate(1, 0), new Coordinate(2, 0)]);

        Assert.Equal(222_638.98, HonuaGeodesicCalculator.MeasureLengthMeters(line), tolerance: 1.0);
        Assert.Equal(0.0, HonuaGeodesicCalculator.MeasureLengthMeters(Wgs84.CreatePoint(new Coordinate(0, 0))));
    }

    [Fact]
    public void MeasureAreaSquareMeters_ComputesEquatorialDegreeAndSubtractsHoles()
    {
        var outer = Wgs84.CreateLinearRing([
            new Coordinate(0, 0),
            new Coordinate(1, 0),
            new Coordinate(1, 1),
            new Coordinate(0, 1),
            new Coordinate(0, 0),
        ]);
        var hole = Wgs84.CreateLinearRing([
            new Coordinate(0.25, 0.25),
            new Coordinate(0.75, 0.25),
            new Coordinate(0.75, 0.75),
            new Coordinate(0.25, 0.75),
            new Coordinate(0.25, 0.25),
        ]);

        var solidArea = HonuaGeodesicCalculator.MeasureAreaSquareMeters(Wgs84.CreatePolygon(outer));
        var donutArea = HonuaGeodesicCalculator.MeasureAreaSquareMeters(Wgs84.CreatePolygon(outer, [hole]));

        Assert.InRange(solidArea, 12_308_000_000.0, 12_310_000_000.0);
        Assert.InRange(donutArea, solidArea * 0.74, solidArea * 0.76);
    }

    [Fact]
    public void MeasureAreaSquareMeters_HandlesAntimeridianPolygon()
    {
        var polygon = Wgs84.CreatePolygon([
            new Coordinate(179.5, 0),
            new Coordinate(-179.5, 0),
            new Coordinate(-179.5, 1),
            new Coordinate(179.5, 1),
            new Coordinate(179.5, 0),
        ]);

        Assert.InRange(HonuaGeodesicCalculator.MeasureAreaSquareMeters(polygon), 12_308_000_000.0, 12_310_000_000.0);
    }

    [Fact]
    public void GeodesicMeasurement_RejectsProjectedSridAndOutOfRangeCoordinates()
    {
        var webMercator = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 3857);
        var projectedLine = webMercator.CreateLineString([new Coordinate(0, 0), new Coordinate(100, 0)]);

        Assert.Throws<ArgumentException>(() => HonuaGeodesicCalculator.MeasureLengthMeters(projectedLine));
        Assert.Throws<ArgumentOutOfRangeException>(() => HonuaGeodesicCalculator.DistanceMeters(new Coordinate(0, 95), new Coordinate(0, 0)));
    }
}
