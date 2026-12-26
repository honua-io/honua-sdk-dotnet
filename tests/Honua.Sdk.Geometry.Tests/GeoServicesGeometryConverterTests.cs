// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Linq;
using System.Text.Json;
using Honua.Sdk.Geometry;
using NetTopologySuite.Algorithm;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public class GeoServicesGeometryConverterTests
{
    [Fact]
    public void ReadGeometry_ParsesPointWithSpatialReference()
    {
        using var document = JsonDocument.Parse(
            """
            {
                "x": -157.8583,
                "y": 21.3069,
                "z": 12.5,
                "spatialReference": { "wkid": 4326, "latestWkid": 4326 }
            }
            """);

        var geometry = GeoServicesGeometryConverter.ReadGeometry(document.RootElement);

        var point = Assert.IsType<Point>(geometry);
        Assert.Equal(4326, point.SRID);
        Assert.Equal(12.5, point.Coordinate.Z);
    }

    [Fact]
    public void ReadGeometry_ParsesPolygonRings()
    {
        using var document = JsonDocument.Parse(
            """
            {
                "rings": [[
                    [-158, 21],
                    [-157, 21],
                    [-157, 22],
                    [-158, 21]
                ]],
                "spatialReference": { "wkid": 4326 }
            }
            """);

        var geometry = GeoServicesGeometryConverter.ReadGeometry(document.RootElement);

        var polygon = Assert.IsType<Polygon>(geometry);
        Assert.Equal(4326, polygon.SRID);
        Assert.Equal(4, polygon.ExteriorRing.NumPoints);
    }

    [Fact]
    public void ReadGeometry_PreservesInteriorRingsForMultipolygon()
    {
        using var document = JsonDocument.Parse(
            """
            {
                "rings": [
                    [[0,0],[0,10],[10,10],[10,0],[0,0]],
                    [[2,2],[8,2],[8,8],[2,8],[2,2]],
                    [[20,0],[20,10],[30,10],[30,0],[20,0]],
                    [[22,2],[28,2],[28,8],[22,8],[22,2]]
                ],
                "spatialReference": { "wkid": 4326 }
            }
            """);

        var geometry = GeoServicesGeometryConverter.ReadGeometry(document.RootElement);

        var multiPolygon = Assert.IsType<MultiPolygon>(geometry);
        Assert.Equal(2, multiPolygon.NumGeometries);

        var firstPolygon = Assert.IsType<Polygon>(multiPolygon.GetGeometryN(0));
        var secondPolygon = Assert.IsType<Polygon>(multiPolygon.GetGeometryN(1));
        Assert.Equal(1, firstPolygon.NumInteriorRings);
        Assert.Equal(1, secondPolygon.NumInteriorRings);
    }

    [Fact]
    public void ReadGeometry_LeadingHoleRing_ClassifiesByOrientationNotPosition()
    {
        // The CCW hole ring is listed FIRST, before the CW outer shell. GeoServices JSON does
        // not mandate shell-before-hole ordering; classification must be by orientation
        // (CW = shell, CCW = hole), so the hole must not be promoted to the exterior.
        using var document = JsonDocument.Parse(
            """
            {
                "rings": [
                    [[2,2],[8,2],[8,8],[2,8],[2,2]],
                    [[0,0],[0,10],[10,10],[10,0],[0,0]]
                ],
                "spatialReference": { "wkid": 4326 }
            }
            """);

        var geometry = GeoServicesGeometryConverter.ReadGeometry(document.RootElement);

        var polygon = Assert.IsType<Polygon>(geometry);
        Assert.True(polygon.IsValid);
        Assert.Equal(1, polygon.NumInteriorRings);
        // Exterior is the 10x10 outer ring; the 6x6 hole is subtracted -> area 100 - 36 = 64.
        Assert.Equal(5, polygon.ExteriorRing.NumPoints);
        Assert.Equal(64.0, polygon.Area, 6);
    }

    [Fact]
    public void WriteGeometry_WritesLinePathWithDimensionality()
    {
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        var line = factory.CreateLineString(
            [
                new CoordinateZM(-158, 21, 10, 1),
                new CoordinateZM(-157, 22, 11, 2),
            ]);

        var json = GeoServicesGeometryConverter.WriteGeometry(line, HonuaSpatialReference.FromWkid(4326));

        Assert.True(json.GetProperty("hasZ").GetBoolean());
        Assert.True(json.GetProperty("hasM").GetBoolean());
        Assert.Equal(JsonValueKind.Array, json.GetProperty("paths").ValueKind);
        Assert.Equal(4326, json.GetProperty("spatialReference").GetProperty("wkid").GetInt32());
    }

    [Fact]
    public void WriteGeometry_WritesXymPathWithoutZPlaceholder()
    {
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        var line = factory.CreateLineString(
            [
                new CoordinateM(-158, 21, 1),
                new CoordinateM(-157, 22, 2),
            ]);

        var json = GeoServicesGeometryConverter.WriteGeometry(line);
        var firstCoordinate = json.GetProperty("paths")[0][0];

        Assert.True(json.GetProperty("hasM").GetBoolean());
        Assert.False(json.TryGetProperty("hasZ", out _));
        Assert.Equal(3, firstCoordinate.GetArrayLength());
        Assert.Equal(1, firstCoordinate[2].GetDouble());
    }

    [Fact]
    public void WriteGeometry_NormalizesPolygonRingOrientationToGeoServicesConvention()
    {
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

        // Exterior wound CCW and hole wound CW: the GeoJSON (RFC 7946) convention, which
        // is the OPPOSITE of GeoServices's clockwise-exterior / counter-clockwise-hole rule. The
        // writer must normalize so a strict GeoServices consumer (and this SDK's orientation-aware
        // reader) does not mis-demote the exterior ring of a multi-ring polygon to a hole.
        var shell = factory.CreateLinearRing(
        [
            new Coordinate(0, 0),
            new Coordinate(10, 0),
            new Coordinate(10, 10),
            new Coordinate(0, 10),
            new Coordinate(0, 0),
        ]);
        var hole = factory.CreateLinearRing(
        [
            new Coordinate(2, 2),
            new Coordinate(2, 8),
            new Coordinate(8, 8),
            new Coordinate(8, 2),
            new Coordinate(2, 2),
        ]);
        Assert.True(Orientation.IsCCW(shell.CoordinateSequence));
        Assert.False(Orientation.IsCCW(hole.CoordinateSequence));

        var polygon = factory.CreatePolygon(shell, [hole]);

        var json = GeoServicesGeometryConverter.WriteGeometry(polygon);

        var rings = json.GetProperty("rings");
        Assert.Equal(2, rings.GetArrayLength());

        // GeoServices convention: clockwise exterior (not CCW), counter-clockwise hole.
        Assert.False(Orientation.IsCCW(ReadRing(rings[0])));
        Assert.True(Orientation.IsCCW(ReadRing(rings[1])));

        // The normalized geometry round-trips back to a polygon with its hole intact.
        var roundTripped = Assert.IsType<Polygon>(GeoServicesGeometryConverter.ReadGeometry(json));
        Assert.Equal(1, roundTripped.NumInteriorRings);
    }

    [Fact]
    public void WriteGeometry_EmptyPoint_WritesNullCoordinatesAndRoundTrips()
    {
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        var emptyPoint = factory.CreatePoint();

        var json = GeoServicesGeometryConverter.WriteGeometry(emptyPoint);

        Assert.Equal(JsonValueKind.Null, json.GetProperty("x").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("y").ValueKind);
        Assert.Equal(4326, json.GetProperty("spatialReference").GetProperty("wkid").GetInt32());

        var roundTripped = Assert.IsType<Point>(GeoServicesGeometryConverter.ReadGeometry(json));
        Assert.True(roundTripped.IsEmpty);
        Assert.Equal(4326, roundTripped.SRID);
    }

    [Fact]
    public void WriteGeometry_NaNPoint_DoesNotCrashUtf8JsonWriter()
    {
        var factory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);
        var nanPoint = factory.CreatePoint(new Coordinate(double.NaN, double.NaN));

        var json = GeoServicesGeometryConverter.WriteGeometry(nanPoint);

        Assert.Equal(JsonValueKind.Null, json.GetProperty("x").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("y").ValueKind);
    }

    [Theory]
    [InlineData(3857, 19_900_000)]
    [InlineData(32604, -19_900_000)]
    public void ReadGeometry_ProjectedEnvelopeWithSwappedEdges_KeepsThemOnlyAcrossTheAntimeridian(int wkid, double firstX)
    {
        var geometry = GeoServicesGeometryConverter.ReadGeometry(JsonElement.Parse(
            $$$"""{"xmin":19900000,"ymin":0,"xmax":-19900000,"ymax":1,"spatialReference":{"wkid":{{{wkid}}}}}"""));

        Assert.Equal(firstX, geometry.Coordinate.X);
    }

    [Fact]
    public void ReadGeometry_AntimeridianGeographicEnvelope_PreservesXminXmaxOrder()
    {
        using var document = JsonDocument.Parse(
            """
            {
                "xmin": 170.0,
                "ymin": -10.0,
                "xmax": -170.0,
                "ymax": 10.0,
                "spatialReference": { "wkid": 4326 }
            }
            """);

        var geometry = GeoServicesGeometryConverter.ReadGeometry(document.RootElement);

        var polygon = Assert.IsType<Polygon>(geometry);
        Assert.Equal(4326, polygon.SRID);
        var coords = polygon.ExteriorRing.Coordinates;
        Assert.Equal(5, coords.Length);
        Assert.Equal(new Coordinate(170.0, -10.0), coords[0]);
        Assert.Equal(new Coordinate(170.0, 10.0), coords[1]);
        Assert.Equal(new Coordinate(-170.0, 10.0), coords[2]);
        Assert.Equal(new Coordinate(-170.0, -10.0), coords[3]);
        Assert.Equal(new Coordinate(170.0, -10.0), coords[4]);
    }

    [Fact]
    public void ReadGeometry_EmptyRingBesideValidRing_IsIgnored()
    {
        using var document = JsonDocument.Parse(
            """
            {
                "rings": [
                    [],
                    [[0,0],[0,10],[10,10],[10,0],[0,0]]
                ],
                "spatialReference": { "wkid": 4326 }
            }
            """);

        var geometry = GeoServicesGeometryConverter.ReadGeometry(document.RootElement);

        var polygon = Assert.IsType<Polygon>(geometry);
        Assert.Equal(100.0, polygon.Area, 6);
    }

    [Theory]
    [InlineData("""{"rings": [[[null, 10], [1, 1], [1, 0], [0, 0]]]}""")]
    [InlineData("""{"points": [[10, null]]}""")]
    public void ReadGeometry_NullCoordinateOrdinate_ThrowsJsonException(string json)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Throws<JsonException>(() => GeoServicesGeometryConverter.ReadGeometry(document.RootElement));
    }

    private static Coordinate[] ReadRing(JsonElement ring)
        => ring.EnumerateArray()
            .Select(coordinate => new Coordinate(coordinate[0].GetDouble(), coordinate[1].GetDouble()))
            .ToArray();
}
