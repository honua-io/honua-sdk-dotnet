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

    private static PlanarGeometryAnalysisOptions In(string crs)
        => new() { SourceSpatialReference = HonuaSpatialReference.Parse(crs) };

    private static HonuaGeofenceDefinition BufferedZone()
        => new() { GeofenceId = "depot", Geometry = new Point(0, 0), BufferDistance = 10 };
}
