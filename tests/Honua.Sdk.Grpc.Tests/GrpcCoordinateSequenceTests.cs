// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public class GrpcCoordinateSequenceTests
{
    private static readonly GeometryFactory Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    [Fact]
    public void PackedOrdinates_2D_RoundTrips()
    {
        var line = Factory.CreateLineString([new Coordinate(-157.8583, 21.3069), new Coordinate(-157.8, 21.275)]);
        var proto = GrpcGeometryConverter.WriteGeometry(
            line,
            new HonuaGrpcGeometryWriteOptions { CoordinateEncoding = HonuaGrpcCoordinateEncoding.PackedOrdinates });

        var path = Assert.Single(proto.Polyline.Paths);
        Assert.Equal(2u, path.Stride);
        Assert.False(path.HasZ);
        Assert.False(path.HasM);
        Assert.Equal(4, path.Ordinates.Count);

        var decoded = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(proto, HonuaSpatialReference.Wgs84));
        Assert.Equal(4326, decoded.SRID);
        Assert.Equal(-157.8583, decoded.GetCoordinateN(0).X, 6);
        Assert.True(double.IsNaN(decoded.GetCoordinateN(0).Z));
        Assert.True(double.IsNaN(decoded.GetCoordinateN(0).M));
    }

    [Fact]
    public void PackedOrdinates_XYZ_XYM_XYZM_RoundTrip()
    {
        var options = new HonuaGrpcGeometryWriteOptions
        {
            CoordinateEncoding = HonuaGrpcCoordinateEncoding.PackedOrdinates,
        };

        var protoXyz = GrpcGeometryConverter.WriteGeometry(
            Factory.CreateLineString([new CoordinateZ(10, 20, 100.5), new CoordinateZ(11, 21, 105.25)]),
            options);
        Assert.Equal(3u, protoXyz.Polyline.Paths[0].Stride);
        Assert.True(protoXyz.Polyline.Paths[0].HasZ);
        Assert.False(protoXyz.Polyline.Paths[0].HasM);
        var decodedXyz = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(protoXyz));
        Assert.Equal(100.5, decodedXyz.GetCoordinateN(0).Z);
        Assert.True(double.IsNaN(decodedXyz.GetCoordinateN(0).M));

        var protoXym = GrpcGeometryConverter.WriteGeometry(
            Factory.CreateLineString([new CoordinateM(10, 20, 1.5), new CoordinateM(11, 21, 2.75)]),
            options);
        Assert.Equal(3u, protoXym.Polyline.Paths[0].Stride);
        Assert.False(protoXym.Polyline.Paths[0].HasZ);
        Assert.True(protoXym.Polyline.Paths[0].HasM);
        var decodedXym = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(protoXym));
        Assert.True(double.IsNaN(decodedXym.GetCoordinateN(0).Z));
        Assert.Equal(2.75, decodedXym.GetCoordinateN(1).M);

        var protoZm = GrpcGeometryConverter.WriteGeometry(
            Factory.CreateLineString([new CoordinateZM(1, 2, 3, 4), new CoordinateZM(5, 6, 7, 8)]),
            options);
        Assert.Equal(4u, protoZm.Polyline.Paths[0].Stride);
        var decodedZm = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(protoZm));
        Assert.Equal(7.0, decodedZm.GetCoordinateN(1).Z);
        Assert.Equal(8.0, decodedZm.GetCoordinateN(1).M);
    }

    [Fact]
    public void PackedOrdinates_LegacyStride3AndStride0_DecodeCorrectly()
    {
        var legacySequence = new Proto.CoordinateSequence { Stride = 3 };
        legacySequence.Ordinates.AddRange([0.0, 1.0, 50.0, 2.0, 3.0, 60.0]);
        var legacyProto = new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { legacySequence } } };
        var decodedLegacy = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(legacyProto));
        Assert.Equal(50.0, decodedLegacy.GetCoordinateN(0).Z);
        Assert.True(double.IsNaN(decodedLegacy.GetCoordinateN(0).M));

        var inferredSequence = new Proto.CoordinateSequence { Stride = 0, HasM = true };
        inferredSequence.Ordinates.AddRange([0.0, 1.0, 5.0, 2.0, 3.0, 6.0]);
        var inferredProto = new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { inferredSequence } } };
        var decodedInferred = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(inferredProto));
        Assert.True(double.IsNaN(decodedInferred.GetCoordinateN(0).Z));
        Assert.Equal(5.0, decodedInferred.GetCoordinateN(0).M);
    }

    [Fact]
    public void QuantizedDeltaCoords_PolygonWithHole_RoundTrips()
    {
        var polygon = Factory.CreatePolygon(
            Factory.CreateLinearRing(
            [
                new Coordinate(-122.5, 37.5),
                new Coordinate(-122.0, 37.5),
                new Coordinate(-122.0, 38.0),
                new Coordinate(-122.5, 38.0),
                new Coordinate(-122.5, 37.5),
            ]),
            [
                Factory.CreateLinearRing(
                [
                    new Coordinate(-122.4, 37.6),
                    new Coordinate(-122.1, 37.6),
                    new Coordinate(-122.1, 37.9),
                    new Coordinate(-122.4, 37.9),
                    new Coordinate(-122.4, 37.6),
                ]),
            ]);
        var transform = new Proto.CoordinateTransform { ScaleX = 1e-5, ScaleY = 1e-5, TranslateX = -122.5, TranslateY = 37.5 };

        var proto = GrpcGeometryConverter.WriteGeometry(
            polygon,
            new HonuaGrpcGeometryWriteOptions
            {
                CoordinateEncoding = HonuaGrpcCoordinateEncoding.QuantizedDelta,
                CoordinateTransform = transform,
            });

        Assert.Equal([0L, 0L, 50000L, 0L, 0L, 50000L, -50000L, 0L, 0L, -50000L], proto.Polygon.Rings[0].DeltaCoords);

        var decoded = Assert.IsType<Polygon>(GrpcGeometryConverter.ReadGeometry(
            proto,
            new HonuaGrpcGeometryReadOptions { SpatialReference = HonuaSpatialReference.Wgs84, CoordinateTransform = transform }));
        Assert.Equal(4326, decoded.SRID);
        Assert.Equal(1, decoded.NumInteriorRings);
        Assert.Equal(-122.0, decoded.ExteriorRing.GetCoordinateN(1).X, 5);
        Assert.Equal(37.9, decoded.GetInteriorRingN(0).GetCoordinateN(2).Y, 5);
    }

    [Fact]
    public void QuantizedDeltaCoords_4DLineString_RoundTripsWithAxisTransforms()
    {
        var transform = new Proto.CoordinateTransform
        {
            ScaleX = 0.01,
            ScaleY = 0.01,
            ScaleZ = 0.1,
            ScaleM = 0.5,
            TranslateX = 100.0,
            TranslateY = 200.0,
            TranslateZ = 10.0,
            TranslateM = 5.0,
        };
        var zmLine = Factory.CreateLineString(
        [
            new CoordinateZM(100.25, 200.50, 12.3, 6.5),
            new CoordinateZM(100.10, 200.80, 15.8, 9.0),
        ]);

        var proto = GrpcGeometryConverter.WriteGeometry(
            zmLine,
            new HonuaGrpcGeometryWriteOptions
            {
                CoordinateEncoding = HonuaGrpcCoordinateEncoding.QuantizedDelta,
                CoordinateTransform = transform,
            });
        var decoded = Assert.IsType<LineString>(GrpcGeometryConverter.ReadGeometry(
            proto,
            new HonuaGrpcGeometryReadOptions { CoordinateTransform = transform }));

        Assert.Equal(100.10, decoded.GetCoordinateN(1).X, 4);
        Assert.Equal(200.80, decoded.GetCoordinateN(1).Y, 4);
        Assert.Equal(15.8, decoded.GetCoordinateN(1).Z, 4);
        Assert.Equal(9.0, decoded.GetCoordinateN(1).M, 4);
    }

    [Fact]
    public void InvalidCoordinateSequencesAndOptions_Throw()
    {
        var line = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(1, 1)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => GrpcGeometryConverter.WriteGeometry(
            line,
            new HonuaGrpcGeometryWriteOptions { CoordinateEncoding = (HonuaGrpcCoordinateEncoding)99 }));

        var badStride = new Proto.CoordinateSequence { Stride = 3, HasZ = true, HasM = true };
        badStride.Ordinates.AddRange([0, 1, 2, 3, 4, 5]);
        Assert.Throws<ArgumentException>(() => GrpcGeometryConverter.ReadGeometry(
            new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { badStride } } }));

        var invalidStride = new Proto.CoordinateSequence { Stride = 5 };
        invalidStride.Ordinates.AddRange([0, 1, 2, 3, 4]);
        Assert.Throws<ArgumentException>(() => GrpcGeometryConverter.ReadGeometry(
            new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { invalidStride } } }));

        var misaligned = new Proto.CoordinateSequence { Stride = 2 };
        misaligned.Ordinates.AddRange([0, 1, 2]);
        Assert.Throws<ArgumentException>(() => GrpcGeometryConverter.ReadGeometry(
            new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { misaligned } } }));

        var delta = new Proto.CoordinateSequence { Stride = 2 };
        delta.DeltaCoords.AddRange([10, 20, 5, -5]);
        Assert.Throws<ArgumentException>(() => GrpcGeometryConverter.ReadGeometry(
            new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { delta } } }));

        Assert.Throws<ArgumentException>(() => GrpcGeometryConverter.ReadGeometry(
            new Proto.Geometry { Polyline = new Proto.PolylineGeometry { Paths = { delta } } },
            new HonuaGrpcGeometryReadOptions
            {
                CoordinateTransform = new Proto.CoordinateTransform { ScaleX = double.NaN, ScaleY = 1 },
            }));

        Assert.Throws<ArgumentOutOfRangeException>(() => GrpcGeometryConverter.WriteGeometry(
            line,
            new HonuaGrpcGeometryWriteOptions
            {
                CoordinateEncoding = HonuaGrpcCoordinateEncoding.QuantizedDelta,
                CoordinateTransform = new Proto.CoordinateTransform { ScaleX = 0, ScaleY = 1 },
            }));
    }

    [Theory]
    [InlineData(HonuaGrpcCoordinateEncoding.PackedOrdinates)]
    [InlineData(HonuaGrpcCoordinateEncoding.QuantizedDelta)]
    public void CompactEncoding_KeepsAVertexWithoutHeightOrMeasure(HonuaGrpcCoordinateEncoding encoding)
    {
        var line = Factory.CreateLineString([new CoordinateZM(1, 2, 7, 100), new CoordinateZM(2, 3, 8, double.NaN), new CoordinateZM(3, 4, double.NaN, 200)]);
        var options = new HonuaGrpcGeometryWriteOptions
        {
            CoordinateEncoding = encoding,
            CoordinateTransform = new Proto.CoordinateTransform { ScaleX = 1, ScaleY = 1, ScaleZ = 1, ScaleM = 1 },
        };

        var decoded = GrpcGeometryConverter.ReadGeometry(GrpcGeometryConverter.WriteGeometry(line, options)).Coordinates;

        Assert.Equal([100, double.NaN, 200], decoded.Select(coordinate => coordinate.M));
        Assert.Equal([7, 8, double.NaN], decoded.Select(coordinate => coordinate.Z));
    }
}
