// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public sealed class AnalysisProjectionTests
{
    public static TheoryData<string> GeographicNames()
        => ["EPSG:4326", "EPSG:4269", "EPSG:4258", "EPSG:4979", "EPSG:4322", "EPSG:4167", "EPSG:7844", "CRS84"];

    [Theory]
    [MemberData(nameof(GeographicNames))]
    public void Analyzer_RefusesDistancesInDegrees(string crs)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => HonuaPlanarGeometryAnalyzer.MeasureDistance(
            new Point(0, 0), new Point(3, 4), In(crs)));
        Assert.Contains("projected CRS", refusal.Message);
    }

    [Theory]
    [MemberData(nameof(GeographicNames))]
    public void GeofenceEvaluator_RefusesBuffersInDegrees(string crs)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => new HonuaGeofenceEvaluator([BufferedZone()], In(crs)));
        Assert.Contains("projected CRS", refusal.Message);
    }

    [Theory]
    [MemberData(nameof(GeographicNames))]
    public void GeometrySrid_IsCheckedLikeAnExplicitSource(string crs)
    {
        var srid = HonuaSpatialReference.Parse(crs).Wkid!.Value;
        Assert.Throws<InvalidOperationException>(() => HonuaPlanarGeometryAnalyzer.MeasureDistance(
            new Point(0, 0) { SRID = srid }, new Point(3, 4) { SRID = srid }));
    }

    [Fact]
    public void GeofenceEvaluator_RefusesAGeographicPositionForAnUnlabelledBuffer()
    {
        var evaluator = new HonuaGeofenceEvaluator([BufferedZone()]);
        Assert.Throws<InvalidOperationException>(() => evaluator.Evaluate(
            new HonuaGeofencePosition { TrackId = "truck", Location = new Point(3, 4) { SRID = 4269 } }));
    }

    [Fact]
    public void ProjectedCrs_IsAccepted()
    {
        Assert.Equal(5, HonuaPlanarGeometryAnalyzer.MeasureDistance(new Point(0, 0), new Point(3, 4), In("EPSG:26904")));
        Assert.NotNull(new HonuaGeofenceEvaluator([BufferedZone()], In("EPSG:26904")));
    }

    [Fact]
    public void AliasAndLatestCode_AreTheSameCrs()
        => Assert.Equal(5, HonuaPlanarGeometryAnalyzer.MeasureDistance(
            new Point(0, 0) { SRID = 102100 }, new Point(3, 4) { SRID = 3857 }));

    private static readonly Point FarAwayInDegrees = new(-7.07, 0) { SRID = 4326 };

    [Fact]
    public void Analyzer_MeasuresAGeometryInItsOwnCrs_NotInTheFallback()
    {
        var square = new Polygon(new LinearRing([new(0, 0), new(50, 0), new(50, 50), new(0, 50), new(0, 0)])) { SRID = 3857 };

        Assert.Equal(2500, HonuaPlanarGeometryAnalyzer.MeasureArea(square, DegreesToWebMercator), 3);
        Assert.False(HonuaPlanarGeometryAnalyzer.Contains(square, FarAwayInDegrees, DegreesToWebMercator));
    }

    [Theory]
    [InlineData(4326)]
    [InlineData(0)]
    public void Geofences_KeepTheCrsOfTheFence_WhenAFallbackIsSet(int positionSrid)
    {
        var position = new HonuaGeofencePosition { Location = new Point(FarAwayInDegrees.Coordinate) { SRID = positionSrid } };
        var evaluator = new HonuaGeofenceEvaluator([MetricYard()], DegreesToWebMercator);
        using var monitor = new GeofenceMonitor(
            [GeofenceZone.FromDefinition(MetricYard())], new GeofenceMonitorOptions { AnalysisOptions = DegreesToWebMercator });

        var evaluation = Assert.Single(evaluator.Evaluate(position));

        Assert.Equal(HonuaGeofenceStatus.Outside, evaluation.Status);
        Assert.InRange(evaluation.Distance, 787_000, 788_000);
        Assert.Empty(monitor.ProcessPosition(position));
    }

    [Fact]
    public void Evaluation_InMetresWithAFallbackInDegrees_StatesMetres()
    {
        var evaluator = new HonuaGeofenceEvaluator([MetricYard()], In("EPSG:4326"));

        var evaluation = Assert.Single(evaluator.Evaluate(new HonuaGeofencePosition { Location = new Point(30, 0) { SRID = 3857 } }));

        Assert.False(evaluation.IsDistanceInDegrees);
    }

    public static TheoryData<int, int> GeometriesWithoutAKnownCrs() => new() { { 3857, 0 }, { 0, 3857 }, { 0, 0 } };

    [Theory]
    [MemberData(nameof(GeometriesWithoutAKnownCrs))]
    public void Geofences_RefuseToCompareCoordinatesOfAnUnknownCrs(int fenceSrid, int positionSrid)
    {
        var fence = MetricYard();
        fence.Geometry.SRID = fenceSrid;
        var position = new HonuaGeofencePosition { Location = new Point(0, 0) { SRID = positionSrid } };
        using var monitor = new GeofenceMonitor([GeofenceZone.FromDefinition(fence)]);

        var refusal = Assert.Throws<InvalidOperationException>(() => new HonuaGeofenceEvaluator([fence]).Evaluate(position));

        Assert.Contains(nameof(PlanarGeometryAnalysisOptions.SourceSpatialReference), refusal.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => monitor.ProcessPosition(position));
        Assert.Equal(
            HonuaGeofenceStatus.Inside,
            Assert.Single(new HonuaGeofenceEvaluator([fence], In("EPSG:3857")).Evaluate(position)).Status);
    }

    [Fact]
    public void Analyzer_RefusesToCompareALabelledGeometryWithAnUnlabelledOne()
    {
        var labelled = new Point(0, 0) { SRID = 3857 };

        Assert.Throws<InvalidOperationException>(() => HonuaPlanarGeometryAnalyzer.MeasureDistance(labelled, new Point(3, 4)));
        Assert.Throws<InvalidOperationException>(() => HonuaPlanarGeometryAnalyzer.Intersects(new Point(3, 4), labelled));
        Assert.Equal(5, HonuaPlanarGeometryAnalyzer.MeasureDistance(labelled, new Point(3, 4), In("EPSG:3857")));
        Assert.Equal(5, HonuaPlanarGeometryAnalyzer.MeasureDistance(new Point(0, 0), new Point(3, 4)));
    }

    public static TheoryData<int, string?, int> SourcesOfResults() => new() { { 4326, "EPSG:3857", 3857 }, { 3857, null, 3857 }, { 0, null, 0 } };

    [Theory]
    [MemberData(nameof(SourcesOfResults))]
    public void Analyzer_ResultsHaveTheSridOfTheirCoordinates(int srid, string? analysisCrs, int expected)
    {
        var options = new PlanarGeometryAnalysisOptions { AnalysisSpatialReference = analysisCrs is null ? null : HonuaSpatialReference.Parse(analysisCrs) };
        var factory = new GeometryFactory(new PrecisionModel(), srid == 3857 ? 0 : srid);
        var line = factory.CreateLineString([new(0, 0), new(1, 1)]);
        line.SRID = srid;

        var nearest = HonuaPlanarGeometryAnalyzer.FindNearestPoints(line, line, options);
        NetTopologySuite.Geometries.Geometry[] results =
        [
            HonuaPlanarGeometryAnalyzer.Buffer(line, 5, options),
            HonuaPlanarGeometryAnalyzer.GetCentroid(line, options),
            HonuaPlanarGeometryAnalyzer.GetEnvelopeGeometry(line, options),
            HonuaPlanarGeometryAnalyzer.Simplify(line, 1, options),
            HonuaPlanarGeometryAnalyzer.Intersect(line, line, options),
            HonuaPlanarGeometryAnalyzer.FindNearestVertex(line, line, options).Vertex,
            nearest.FirstPoint,
            nearest.SecondPoint,
        ];

        Assert.All(results, result => Assert.Equal(expected, result.SRID));
    }

    private static PlanarGeometryAnalysisOptions DegreesToWebMercator => new()
    {
        SourceSpatialReference = HonuaSpatialReference.Wgs84,
        AnalysisSpatialReference = HonuaSpatialReference.WebMercator,
    };

    private static HonuaGeofenceDefinition MetricYard()
        => new() { GeofenceId = "yard", Geometry = HonuaPlanarGeometryAnalyzer.Buffer(new Point(0, 0) { SRID = 3857 }, 20) };

    private static PlanarGeometryAnalysisOptions In(string crs)
        => new() { SourceSpatialReference = HonuaSpatialReference.Parse(crs) };

    private static HonuaGeofenceDefinition BufferedZone()
        => new() { GeofenceId = "depot", Geometry = new Point(0, 0), BufferDistance = 10 };
}
