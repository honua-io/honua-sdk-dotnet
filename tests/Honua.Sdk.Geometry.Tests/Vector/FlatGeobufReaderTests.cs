// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;
using Xunit;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class FlatGeobufReaderTests
{
    [Fact]
    public async Task FlatGeobuf_ReadsHeaderSkipsSpatialIndexAndStreamsTypedFeatures()
    {
        var payload = BuildSyntheticFlatGeobuf();

        using var headerStream = new MemoryStream(payload);
        var header = await FlatGeobufVectorPayloadReader.ReadHeaderAsync(headerStream);
        Assert.Equal("parks", header.Name);
        Assert.Equal(FlatGeobufGeometryType.Point, header.GeometryType);
        Assert.Equal("EPSG:4326", header.Crs);
        Assert.Equal(4326, header.Srid);
        Assert.Equal(1UL, header.FeaturesCount);
        Assert.Equal(2, header.Columns.Count);

        using var setStream = new MemoryStream(payload);
        var set = await VectorPayloadReaders.ReadAsync(setStream, VectorPayloadFormat.FlatGeobuf);
        Assert.Equal(VectorPayloadFormat.FlatGeobuf, set.Format);
        Assert.Equal("EPSG:4326", set.Crs);
        Assert.Single(set.Features);

        var feature = set.Features[0];
        var pt = Assert.IsType<Point>(feature.Geometry);
        Assert.Equal(-122.4194, pt.X, 4);
        Assert.Equal(37.7749, pt.Y, 4);
        Assert.Equal("Golden Gate", feature.Attributes["name"].GetString());
        Assert.Equal(42, feature.Attributes["id"].GetInt32());

        using var streamingStream = new MemoryStream(payload);
        var streamed = new List<VectorPayloadFeature>();
        await foreach (var item in FlatGeobufVectorPayloadReader.ReadStreamingAsync(streamingStream))
        {
            streamed.Add(item);
        }

        Assert.Single(streamed);
        Assert.Equal("Golden Gate", streamed[0].Attributes["name"].GetString());
    }

    [Fact]
    public async Task FlatGeobuf_SkipsIndexedSingleFeatureRTreeCorrectly()
    {
        using var output = new MemoryStream();
        output.Write([0x66, 0x67, 0x62, 0x03, 0x66, 0x67, 0x62, 0x00]);
        WriteLengthPrefixed(output, BuildFlatGeobufHeaderMessage(indexNodeSize: 16));
        output.Write(new byte[80]); // root + leaf node (2 * 40 bytes) for 1 indexed feature
        WriteLengthPrefixed(output, BuildFlatGeobufPointFeatureMessage(-122.4194, 37.7749, 7, "Indexed Park"));

        using var stream = new MemoryStream(output.ToArray());
        var set = await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.FlatGeobuf);
        Assert.Single(set.Features);
        Assert.Equal("Indexed Park", set.Features[0].Attributes["name"].GetString());
    }

    [Fact]
    public async Task Query_ComparesADateTimeColumnAsTimes()
    {
        using var file = new MemoryStream();
        file.Write([0x66, 0x67, 0x62, 0x03, 0x66, 0x67, 0x62, 0x00]);
        WriteLengthPrefixed(file, BuildFlatGeobufHeaderMessage(indexNodeSize: 0, FlatGeobufColumnType.DateTime));
        WriteLengthPrefixed(file, BuildFlatGeobufPointFeatureMessage(-122, 37, 1, "2026-01-01T05:00:00+05:00"));
        WriteLengthPrefixed(file, BuildFlatGeobufPointFeatureMessage(-122, 37, 2, "2026-01-01T01:00:00Z"));
        file.Position = 0;

        var rows = await VectorPayloadReaders.ReadAsync(
            file, VectorPayloadFormat.FlatGeobuf, new VectorPayloadReadOptions { Query = new VectorPayloadQuery { OrderBy = "name" } });

        Assert.Equal([1, 2], rows.Features.Select(row => row.Attributes["id"].GetInt32()));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(10)]
    public async Task ReadAsync_CollectionsInsideCollections_AreRead(int depth)
    {
        var geometry = await ReadGeometryAsync(builder => NestCollections(builder, depth));

        Assert.Equal(new Coordinate(1, 2), Assert.Single(geometry!.Coordinates));
    }

    [Fact]
    public async Task ReadAsync_CollectionsNestedTooDeep_AreRefused()
        => await Assert.ThrowsAsync<NotSupportedException>(() => ReadGeometryAsync(static builder => NestCollections(builder, 70)));

    [Fact]
    public async Task ReadAsync_PartsThatAreReadAgainAndAgain_AreInvalid()
        => await Assert.ThrowsAsync<InvalidDataException>(() => ReadGeometryAsync(static builder =>
        {
            var geometry = CreatePoint(builder);
            for (var level = 0; level < 40; level++)
            {
                var twice = builder.CreateOffsetVector([geometry, geometry]);
                geometry = builder.CreateTable(8, [Field.Offset(7, twice), Field.Byte(6, (byte)FlatGeobufGeometryType.GeometryCollection)]);
            }

            return geometry;
        }));

    [Theory]
    [InlineData(FlatGeobufGeometryType.MultiPolygon)]
    [InlineData(FlatGeobufGeometryType.CurvePolygon)]
    public async Task ReadAsync_PositionsWithoutTheParts_AreInvalid(FlatGeobufGeometryType type)
        => await Assert.ThrowsAsync<InvalidDataException>(() => ReadGeometryAsync(builder => builder.CreateTable(
            8, [Field.Offset(1, builder.CreateDoubleVector([0, 0, 1, 0, 1, 1, 0, 0])), Field.Byte(6, (byte)type)])));

    [Fact]
    public async Task FileCutBetweenFeatures_IsInvalid()
    {
        using var file = new MemoryStream();
        file.Write([0x66, 0x67, 0x62, 0x03, 0x66, 0x67, 0x62, 0x00]);
        WriteLengthPrefixed(file, BuildFlatGeobufHeaderMessage(indexNodeSize: 0));

        file.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => FlatGeobufVectorPayloadReader.Instance.ReadAsync(file));
        file.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var feature in FlatGeobufVectorPayloadReader.ReadStreamingAsync(file))
            {
                Assert.Fail($"The file holds no feature, but {feature.Id} was read.");
            }
        });
    }

    [Fact]
    public async Task ReadAsync_PartOfAnotherType_IsInvalid()
        => await Assert.ThrowsAsync<InvalidDataException>(() => ReadGeometryAsync(
            static builder => CreateParent(builder, FlatGeobufGeometryType.MultiCurve, CreatePoint(builder))));

    [Fact]
    public async Task ReadAsync_PartsOfAnUnknownType_AreRefused()
        => await Assert.ThrowsAsync<NotSupportedException>(() => ReadGeometryAsync(
            static builder => CreateParent(builder, (FlatGeobufGeometryType)200, CreatePoint(builder))));

    private static async Task<NetTopologySuite.Geometries.Geometry?> ReadGeometryAsync(Func<BackwardFlatBufferBuilder, int> createGeometry)
    {
        var builder = new BackwardFlatBufferBuilder();
        var feature = builder.Finish(builder.CreateTable(2, [Field.Offset(0, createGeometry(builder))]));
        using var file = new MemoryStream();
        file.Write([0x66, 0x67, 0x62, 0x03, 0x66, 0x67, 0x62, 0x00]);
        WriteLengthPrefixed(file, BuildFlatGeobufHeaderMessage(indexNodeSize: 0));
        WriteLengthPrefixed(file, feature);
        file.Position = 0;
        return Assert.Single((await FlatGeobufVectorPayloadReader.Instance.ReadAsync(file)).Features).Geometry;
    }

    private static int NestCollections(BackwardFlatBufferBuilder builder, int depth)
    {
        var geometry = CreatePoint(builder);
        for (var level = 0; level < depth; level++)
        {
            geometry = CreateParent(builder, FlatGeobufGeometryType.GeometryCollection, geometry);
        }

        return geometry;
    }

    private static int CreatePoint(BackwardFlatBufferBuilder builder)
        => builder.CreateTable(8, [Field.Offset(1, builder.CreateDoubleVector([1, 2])), Field.Byte(6, (byte)FlatGeobufGeometryType.Point)]);

    private static int CreateParent(BackwardFlatBufferBuilder builder, FlatGeobufGeometryType type, int part)
        => builder.CreateTable(8, [Field.Offset(7, builder.CreateOffsetVector([part])), Field.Byte(6, (byte)type)]);

    private static byte[] BuildSyntheticFlatGeobuf()
    {
        using var output = new MemoryStream();
        output.Write([0x66, 0x67, 0x62, 0x03, 0x66, 0x67, 0x62, 0x00]);
        WriteLengthPrefixed(output, BuildFlatGeobufHeaderMessage(indexNodeSize: 0));
        WriteLengthPrefixed(output, BuildFlatGeobufPointFeatureMessage(-122.4194, 37.7749, 42, "Golden Gate"));
        return output.ToArray();
    }

    private static byte[] BuildFlatGeobufHeaderMessage(
        ushort indexNodeSize, FlatGeobufColumnType nameType = FlatGeobufColumnType.Utf8String)
    {
        var b = new BackwardFlatBufferBuilder();
        var col0Name = b.CreateString("id");
        var col0 = b.CreateTable(2, [Field.Offset(0, col0Name), Field.Byte(1, (byte)FlatGeobufColumnType.Int32)]);
        var col1Name = b.CreateString("name");
        var col1 = b.CreateTable(2, [Field.Offset(0, col1Name), Field.Byte(1, (byte)nameType)]);
        var columnsVec = b.CreateOffsetVector([col0, col1]);

        var orgStr = b.CreateString("EPSG");
        var crsTable = b.CreateTable(2, [Field.Offset(0, orgStr), Field.Int32(1, 4326)]);
        var nameStr = b.CreateString("parks");
        var envVec = b.CreateDoubleVector([-123.0, 37.0, -122.0, 38.0]);

        var root = b.CreateTable(11,
        [
            Field.Offset(0, nameStr),
            Field.Offset(1, envVec),
            Field.Byte(2, (byte)FlatGeobufGeometryType.Point),
            Field.Offset(7, columnsVec),
            Field.UInt64(8, 1UL),
            Field.UInt16(9, indexNodeSize),
            Field.Offset(10, crsTable),
        ]);
        return b.Finish(root);
    }

    private static byte[] BuildFlatGeobufPointFeatureMessage(double x, double y, int id, string name)
    {
        var b = new BackwardFlatBufferBuilder();
        var xyVec = b.CreateDoubleVector([x, y]);
        var geomTable = b.CreateTable(7, [Field.Offset(1, xyVec), Field.Byte(6, (byte)FlatGeobufGeometryType.Point)]);

        using var props = new MemoryStream();
        var nameBytes = Encoding.UTF8.GetBytes(name);
        WriteUInt16(props, 0);
        WriteInt32(props, id);
        WriteUInt16(props, 1);
        WriteUInt32(props, (uint)nameBytes.Length);
        props.Write(nameBytes);
        var propsVec = b.CreateByteVector(props.ToArray());

        var root = b.CreateTable(2, [Field.Offset(0, geomTable), Field.Offset(1, propsVec)]);
        return b.Finish(root);
    }

    private static void WriteLengthPrefixed(Stream output, byte[] message)
    {
        WriteUInt32(output, (uint)message.Length);
        output.Write(message);
    }

    private static void WriteUInt16(Stream s, ushort v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, v); s.Write(b); }
    private static void WriteInt32(Stream s, int v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteInt32LittleEndian(b, v); s.Write(b); }
    private static void WriteUInt32(Stream s, uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); s.Write(b); }

    private readonly record struct Field(int Slot, int Kind, ulong Scalar, int TargetOffset)
    {
        public static Field Byte(int slot, byte value) => new(slot, 1, value, 0);
        public static Field UInt16(int slot, ushort value) => new(slot, 2, value, 0);
        public static Field Int32(int slot, int value) => new(slot, 3, unchecked((uint)value), 0);
        public static Field UInt64(int slot, ulong value) => new(slot, 4, value, 0);
        public static Field Offset(int slot, int offset) => new(slot, 5, 0, offset);
    }

    private sealed class BackwardFlatBufferBuilder
    {
        private readonly byte[] _buf = new byte[4096];
        private int _pos = 4096;

        private int Offset => _buf.Length - _pos;

        public int CreateString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            Align(4);
            var pad = (4 - ((bytes.Length + 1) % 4)) % 4;
            for (var i = 0; i < pad; i++)
            {
                PrependByte(0);
            }

            PrependByte(0);
            PrependBytes(bytes);
            PrependInt32(bytes.Length);
            return Offset;
        }

        public int CreateByteVector(byte[] bytes)
        {
            Align(4);
            var pad = (4 - (bytes.Length % 4)) % 4;
            for (var i = 0; i < pad; i++)
            {
                PrependByte(0);
            }

            PrependBytes(bytes);
            PrependInt32(bytes.Length);
            return Offset;
        }

        public int CreateDoubleVector(double[] values)
        {
            Align(8);
            for (var i = values.Length - 1; i >= 0; i--)
            {
                PrependDouble(values[i]);
            }

            PrependInt32(values.Length);
            return Offset;
        }

        public int CreateOffsetVector(int[] targets)
        {
            Align(4);
            for (var i = targets.Length - 1; i >= 0; i--)
            {
                PrependOffset(targets[i]);
            }

            PrependInt32(targets.Length);
            return Offset;
        }

        public int CreateTable(int slotCount, Field[] fields)
        {
            Align(8);
            var tableEnd = Offset;
            var fieldOffsets = new Dictionary<int, int>();

            foreach (var f in fields)
            {
                switch (f.Kind)
                {
                    case 1: PrependByte((byte)f.Scalar); break;
                    case 2: Align(2); PrependUInt16((ushort)f.Scalar); break;
                    case 3: Align(4); PrependInt32(unchecked((int)(uint)f.Scalar)); break;
                    case 4: Align(8); PrependUInt64(f.Scalar); break;
                    case 5: Align(4); PrependOffset(f.TargetOffset); break;
                }

                fieldOffsets[f.Slot] = Offset;
            }

            Align(4);
            PrependInt32(0); // placeholder for vtable soffset
            var tableStart = Offset;
            var tableSize = (ushort)(tableStart - tableEnd);

            var vtableSize = (ushort)(4 + (slotCount * 2));
            for (var s = slotCount - 1; s >= 0; s--)
            {
                var rel = fieldOffsets.TryGetValue(s, out var fOff) ? (ushort)(tableStart - fOff) : (ushort)0;
                PrependUInt16(rel);
            }

            PrependUInt16(tableSize);
            PrependUInt16(vtableSize);
            var vtableStart = Offset;

            var tablePos = _buf.Length - tableStart;
            BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(tablePos), vtableStart - tableStart);
            return tableStart;
        }

        public byte[] Finish(int rootTableOffset)
        {
            Align(4);
            PrependOffset(rootTableOffset);
            return _buf[_pos..].ToArray();
        }

        private void Align(int alignment)
        {
            while ((_buf.Length - _pos) % alignment != 0)
            {
                PrependByte(0);
            }
        }

        private void PrependByte(byte value) => _buf[--_pos] = value;

        private void PrependBytes(byte[] bytes)
        {
            _pos -= bytes.Length;
            bytes.CopyTo(_buf, _pos);
        }

        private void PrependUInt16(ushort v) { _pos -= 2; BinaryPrimitives.WriteUInt16LittleEndian(_buf.AsSpan(_pos), v); }
        private void PrependInt32(int v) { _pos -= 4; BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(_pos), v); }
        private void PrependUInt64(ulong v) { _pos -= 8; BinaryPrimitives.WriteUInt64LittleEndian(_buf.AsSpan(_pos), v); }
        private void PrependDouble(double v) { _pos -= 8; BinaryPrimitives.WriteDoubleLittleEndian(_buf.AsSpan(_pos), v); }

        private void PrependOffset(int targetOffset)
        {
            _pos -= 4;
            var currentOffset = _buf.Length - _pos;
            BinaryPrimitives.WriteUInt32LittleEndian(_buf.AsSpan(_pos), (uint)(currentOffset - targetOffset));
        }
    }
}
