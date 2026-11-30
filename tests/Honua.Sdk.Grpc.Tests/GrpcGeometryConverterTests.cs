// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public class GrpcGeometryConverterTests
{
    private static readonly GeometryFactory Wgs84Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    [Fact]
    public void Point_AllCoordinateDimensions_RoundTripWithSrid()
    {
        var points = new[]
        {
            Wgs84Factory.CreatePoint(new Coordinate(-157.8583, 21.3069)),
            Wgs84Factory.CreatePoint(new CoordinateZ(-157.8583, 21.3069, 12.5)),
            Wgs84Factory.CreatePoint(new CoordinateM(-157.8583, 21.3069, 4.25)),
            Wgs84Factory.CreatePoint(new CoordinateZM(-157.8583, 21.3069, 12.5, 4.25)),
        };

        foreach (var original in points)
        {
            var proto = GrpcGeometryConverter.WriteGeometry(original);
            Assert.Equal(Proto.Geometry.ShapeOneofCase.Point, proto.ShapeCase);

            var decoded = Assert.IsType<Point>(GrpcGeometryConverter.ReadGeometry(proto, HonuaSpatialReference.Wgs84));
            Assert.Equal(4326, decoded.SRID);
            Assert.Equal(original.X, decoded.X);
            Assert.Equal(original.Y, decoded.Y);
            AssertOrdinateEqual(original.Coordinate.Z, decoded.Coordinate.Z);
            AssertOrdinateEqual(original.Coordinate.M, decoded.Coordinate.M);
        }
    }

    [Fact]
    public void MultiPoint_RoundTripsWithZAndM()
    {
        var multiPoint = Wgs84Factory.CreateMultiPoint(
        [
            Wgs84Factory.CreatePoint(new CoordinateZ(-122.4, 37.8, 15.0)),
            Wgs84Factory.CreatePoint(new CoordinateM(-122.3, 37.7, 9.5)),
            Wgs84Factory.CreatePoint(new CoordinateZM(-122.2, 37.6, 20.0, 11.25)),
        ]);

        var proto = GrpcGeometryConverter.WriteGeometry(multiPoint);
        Assert.Equal(Proto.Geometry.ShapeOneofCase.MultiPoint, proto.ShapeCase);
        Assert.Equal(3, proto.MultiPoint.Points.Count);

        var decoded = Assert.IsType<MultiPoint>(GrpcGeometryConverter.ReadGeometry(proto, HonuaSpatialReference.Wgs84));
        Assert.Equal(4326, decoded.SRID);
        Assert.Equal(15.0, decoded.GetGeometryN(0).Coordinate.Z);
        Assert.True(double.IsNaN(decoded.GetGeometryN(0).Coordinate.M));
        Assert.True(double.IsNaN(decoded.GetGeometryN(1).Coordinate.Z));
        Assert.Equal(9.5, decoded.GetGeometryN(1).Coordinate.M);
        Assert.Equal(20.0, decoded.GetGeometryN(2).Coordinate.Z);
        Assert.Equal(11.25, decoded.GetGeometryN(2).Coordinate.M);
    }

    [Fact]
    public void LineString_And_MultiLineString_RoundTripWithOrdinates()
    {
        var line = Wgs84Factory.CreateLineString([new CoordinateM(-158, 21, 1), new CoordinateM(-157, 22, 2)]);
        var lineProto = GrpcGeometryConverter.WriteGeometry(line);
        Assert.Equal(Proto.Geometry.ShapeOneofCase.Polyline, lineProto.ShapeCase);
        Assert.False(lineProto.Polyline.Paths[0].Coords[0].HasZ);
        Assert.True(lineProto.Polyline.Paths[0].Coords[0].HasM);

        var decodedLine = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(lineProto, HonuaSpatialReference.Wgs84));
        Assert.Equal(4326, decodedLine.SRID);
        Assert.Equal(2, decodedLine.GetCoordinateN(1).M);

        var multiLine = Wgs84Factory.CreateMultiLineString(
        [
            Wgs84Factory.CreateLineString([new CoordinateZ(0, 0, 10), new CoordinateZ(1, 1, 20)]),
            Wgs84Factory.CreateLineString([new CoordinateZ(2, 2, 30), new CoordinateZ(3, 3, 40)]),
        ]);
        var multiProto = GrpcGeometryConverter.WriteGeometry(multiLine);
        var decodedMulti = Assert.IsType<MultiLineString>(GrpcGeometryConverter.ReadGeometry(multiProto, HonuaSpatialReference.WebMercator));
        Assert.Equal(3857, decodedMulti.SRID);
        Assert.Equal(2, decodedMulti.NumGeometries);
        Assert.Equal(40, decodedMulti.GetGeometryN(1).Coordinates[1].Z);
    }

    [Fact]
    public void Polygon_RoundTripsWithInteriorRingsAndZm()
    {
        var polygon = CreatePolygonWithHole();

        var proto = GrpcGeometryConverter.WriteGeometry(polygon);
        Assert.Equal(Proto.Geometry.ShapeOneofCase.Polygon, proto.ShapeCase);
        Assert.Equal(2, proto.Polygon.Rings.Count);

        var decoded = Assert.IsType<Polygon>(GrpcGeometryConverter.ReadGeometry(proto, HonuaSpatialReference.Wgs84));
        Assert.Equal(4326, decoded.SRID);
        Assert.Equal(1, decoded.NumInteriorRings);
        Assert.True(decoded.EqualsTopologically(polygon));
        Assert.Equal(3, decoded.ExteriorRing.GetCoordinateN(2).Z);
        Assert.Equal(70, decoded.GetInteriorRingN(0).GetCoordinateN(2).M);
    }

    [Fact]
    public void ReadGeometry_OpenPolygonRingIsAutomaticallyClosed()
    {
        var openRing = new Proto.CoordinateSequence();
        openRing.Coords.Add(new Proto.Coordinate { X = 0, Y = 0, Z = 10, M = 100 });
        openRing.Coords.Add(new Proto.Coordinate { X = 0, Y = 5, Z = 11, M = 101 });
        openRing.Coords.Add(new Proto.Coordinate { X = 5, Y = 5, Z = 12, M = 102 });
        openRing.Coords.Add(new Proto.Coordinate { X = 5, Y = 0, Z = 13, M = 103 });
        var proto = new Proto.Geometry { Polygon = new Proto.PolygonGeometry { Rings = { openRing } } };

        var closed = Assert.IsType<Polygon>(GrpcGeometryConverter.ReadGeometry(proto));
        Assert.Equal(5, closed.ExteriorRing.NumPoints);
        Assert.Equal(closed.ExteriorRing.GetCoordinateN(0).X, closed.ExteriorRing.GetCoordinateN(4).X);
        Assert.Equal(10, closed.ExteriorRing.GetCoordinateN(4).Z);
        Assert.Equal(100, closed.ExteriorRing.GetCoordinateN(4).M);
    }

    [Fact]
    public void MultiPolygon_RoundTripsWithHoles()
    {
        var first = CreatePolygonWithHole();
        var second = Wgs84Factory.CreatePolygon(
        [
            new Coordinate(20, 0),
            new Coordinate(20, 10),
            new Coordinate(30, 10),
            new Coordinate(30, 0),
            new Coordinate(20, 0),
        ]);
        var multiPolygon = Wgs84Factory.CreateMultiPolygon([first, second]);

        var proto = GrpcGeometryConverter.WriteGeometry(multiPolygon);
        Assert.Equal(Proto.Geometry.ShapeOneofCase.MultiPolygon, proto.ShapeCase);
        Assert.Equal(2, proto.MultiPolygon.Polygons.Count);

        var decoded = Assert.IsType<MultiPolygon>(GrpcGeometryConverter.ReadGeometry(proto, HonuaSpatialReference.Wgs84));
        Assert.Equal(4326, decoded.SRID);
        Assert.Equal(2, decoded.NumGeometries);
        Assert.True(decoded.EqualsTopologically(multiPolygon));
    }

    [Fact]
    public void EmptyGeometries_RoundTripPreservingTypeAndSrid()
    {
        var emptyMultiPoint = GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreateMultiPoint([]));
        var decodedMultiPoint = Assert.IsType<MultiPoint>(GrpcGeometryConverter.ReadGeometry(emptyMultiPoint, HonuaSpatialReference.WebMercator));
        Assert.True(decodedMultiPoint.IsEmpty);
        Assert.Equal(3857, decodedMultiPoint.SRID);

        var emptyLine = GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreateLineString());
        Assert.True(Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(emptyLine)).IsEmpty);

        var emptyMultiLine = GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreateMultiLineString());
        Assert.True(Assert.IsType<MultiLineString>(GrpcGeometryConverter.ReadGeometry(emptyMultiLine)).IsEmpty);

        var emptyPolygon = GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreatePolygon());
        Assert.Empty(emptyPolygon.Polygon.Rings);
        var decodedPolygon = Assert.IsType<Polygon>(GrpcGeometryConverter.ReadGeometry(emptyPolygon, HonuaSpatialReference.Wgs84));
        Assert.True(decodedPolygon.IsEmpty);
        Assert.Equal(4326, decodedPolygon.SRID);

        var emptyMultiPolygon = GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreateMultiPolygon());
        Assert.True(Assert.IsType<MultiPolygon>(GrpcGeometryConverter.ReadGeometry(emptyMultiPolygon)).IsEmpty);
    }

    [Fact]
    public void ReadGeometry_FactoryOverrideAndLatestWkidFallback()
    {
        var proto = new Proto.Geometry { Point = new Proto.PointGeometry { X = 500000, Y = 4200000 } };
        var customFactory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: 26910);

        var withFactory = Assert.IsType<Point>(
            GrpcGeometryConverter.ReadGeometry(proto, HonuaSpatialReference.Wgs84, customFactory));
        Assert.Same(customFactory, withFactory.Factory);
        Assert.Equal(26910, withFactory.SRID);

        var wktWithLatest = GrpcGeometryConverter.ReadSpatialReference(
            new Proto.SpatialReference { Wkt = "GEOGCS[\"WGS 84\"]", LatestWkid = 4326 });
        Assert.Equal(4326, GrpcGeometryConverter.ReadGeometry(proto, wktWithLatest).SRID);
        Assert.Equal(NtsGeometryServices.Instance.CreateGeometryFactory().SRID, GrpcGeometryConverter.ReadGeometry(proto).SRID);
    }

    [Fact]
    public void SpatialReference_RoundTripsWkidWktAndVerticalWkid()
    {
        Assert.Null(GrpcGeometryConverter.WriteSpatialReference(null));
        Assert.Null(GrpcGeometryConverter.ReadSpatialReference(null));
        Assert.Null(GrpcGeometryConverter.ReadSpatialReference(new Proto.SpatialReference()));

        var wkidRoundTrip = GrpcGeometryConverter.ReadSpatialReference(
            GrpcGeometryConverter.WriteSpatialReference(HonuaSpatialReference.FromWkid(3857)));
        Assert.NotNull(wkidRoundTrip);
        Assert.Equal(3857, wkidRoundTrip.Wkid);
        Assert.Equal(3857, wkidRoundTrip.LatestWkid);

        var wktProto = new Proto.SpatialReference
        {
            Wkid = 102100,
            LatestWkid = 3857,
            Wkt = "PROJCS[\"WGS_1984_Web_Mercator_Auxiliary_Sphere\"]",
        };
        var wktRoundTrip = GrpcGeometryConverter.ReadSpatialReference(wktProto);
        Assert.NotNull(wktRoundTrip);
        Assert.Equal(102100, wktRoundTrip.Wkid);
        Assert.Equal(3857, wktRoundTrip.LatestWkid);
        Assert.Equal(wktProto.Wkt, wktRoundTrip.Wkt);

        var compound = HonuaSpatialReference.FromWkid(4326).WithVerticalWkid(5773, 5773);
        var compoundRoundTrip = GrpcGeometryConverter.ReadSpatialReference(
            GrpcGeometryConverter.WriteSpatialReference(compound));
        Assert.NotNull(compoundRoundTrip);
        Assert.Equal(5773, compoundRoundTrip.VcsWkid);
        Assert.Equal(5773, compoundRoundTrip.LatestVcsWkid);

        var latestOnly = GrpcGeometryConverter.ReadSpatialReference(
            new Proto.SpatialReference { LatestWkid = 4326, LatestVcsWkid = 5703 });
        Assert.NotNull(latestOnly);
        Assert.Equal(4326, latestOnly.Wkid);
        Assert.Equal(5703, latestOnly.VcsWkid);
    }

    [Fact]
    public void UnsupportedAndNullGeometryInputs_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => GrpcGeometryConverter.ReadGeometry(null!));
        Assert.Throws<ArgumentNullException>(() => GrpcGeometryConverter.ReadGeometry(new Proto.Geometry(), (HonuaGrpcGeometryReadOptions)null!));
        Assert.Throws<ArgumentNullException>(() => GrpcGeometryConverter.WriteGeometry(null!));
        Assert.Throws<ArgumentNullException>(() => GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreatePolygon(), null!));
        Assert.Throws<ArgumentException>(() => GrpcGeometryConverter.ReadGeometry(new Proto.Geometry()));
        Assert.Throws<NotSupportedException>(() => GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreatePoint()));
        Assert.Throws<NotSupportedException>(() => GrpcGeometryConverter.WriteGeometry(Wgs84Factory.CreateGeometryCollection([])));
    }

    private static Polygon CreatePolygonWithHole()
    {
        return Wgs84Factory.CreatePolygon(
            Wgs84Factory.CreateLinearRing(
            [
                new CoordinateZM(0, 0, 1, 10),
                new CoordinateZM(0, 10, 2, 20),
                new CoordinateZM(10, 10, 3, 30),
                new CoordinateZM(10, 0, 4, 40),
                new CoordinateZM(0, 0, 1, 10),
            ]),
            [
                Wgs84Factory.CreateLinearRing(
                [
                    new CoordinateZM(2, 2, 5, 50),
                    new CoordinateZM(8, 2, 6, 60),
                    new CoordinateZM(8, 8, 7, 70),
                    new CoordinateZM(2, 8, 8, 80),
                    new CoordinateZM(2, 2, 5, 50),
                ]),
            ]);
    }

    private static void AssertOrdinateEqual(double expected, double actual)
    {
        if (double.IsNaN(expected))
        {
            Assert.True(double.IsNaN(actual));
        }
        else
        {
            Assert.Equal(expected, actual);
        }
    }
}
