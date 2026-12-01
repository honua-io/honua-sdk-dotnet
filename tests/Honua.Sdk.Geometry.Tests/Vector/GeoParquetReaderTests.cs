// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Xunit;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class GeoParquetReaderTests
{
    [Fact]
    public async Task GeoParquet_ReadsMetadataAndDecodesWkbFeaturesUncompressedAndGzip()
    {
        var uncompressed = BuildSyntheticGeoParquet(codec: 0);
        var gzipped = BuildSyntheticGeoParquet(codec: 2);

        using var metaStream = new MemoryStream(uncompressed);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream);
        Assert.Equal(2, metadata.FormatVersion);
        Assert.Equal(1, metadata.RowCount);
        Assert.NotNull(metadata.Geo);
        Assert.Equal("1.1.0", metadata.Geo!.Version);
        Assert.Equal("geometry", metadata.Geo.PrimaryColumn);
        Assert.Equal("EPSG:4326", metadata.Geo.Columns["geometry"].Crs);

        foreach (var candidate in new[] { uncompressed, gzipped })
        {
            using var stream = new MemoryStream(candidate);
            var set = await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.GeoParquet);
            Assert.Equal(VectorPayloadFormat.GeoParquet, set.Format);
            Assert.Equal(1, set.NumberReturned);
            Assert.Equal("EPSG:4326", set.Crs);
            Assert.Single(set.Features);

            var feature = set.Features[0];
            var pt = Assert.IsType<Point>(feature.Geometry);
            Assert.Equal(-157.8583, pt.X, 4);
            Assert.Equal(21.3069, pt.Y, 4);
            Assert.Equal("Honolulu", feature.Attributes["city"].GetString());
            Assert.Equal(101L, feature.Attributes["id"].GetInt64());
        }
    }

    [Fact]
    public async Task GeoParquet_UnsupportedCodecReportsActionableNotSupportedWhileMetadataSucceeds()
    {
        var snappy = BuildSyntheticGeoParquet(codec: 1);

        using var metaStream = new MemoryStream(snappy);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream);
        Assert.Equal(1, metadata.RowCount);
        Assert.Equal("1.1.0", metadata.Geo!.Version);

        using var dataStream = new MemoryStream(snappy);
        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => VectorPayloadReaders.ReadAsync(dataStream, VectorPayloadFormat.GeoParquet));
        Assert.Contains("SNAPPY", ex.Message, StringComparison.Ordinal);
    }

    private static byte[] BuildSyntheticGeoParquet(int codec)
    {
        var wkb = new WKBWriter().Write(new Point(-157.8583, 21.3069));
        using var file = new MemoryStream();
        file.Write("PAR1"u8);

        var idPlain = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(idPlain, 101L);
        var (idOffset, idCompSize) = WriteParquetDataPage(file, idPlain, codec, numValues: 1);

        var cityBytes = Encoding.UTF8.GetBytes("Honolulu");
        var cityPlain = new byte[4 + cityBytes.Length];
        BinaryPrimitives.WriteInt32LittleEndian(cityPlain, cityBytes.Length);
        cityBytes.CopyTo(cityPlain, 4);
        var (cityOffset, cityCompSize) = WriteParquetDataPage(file, cityPlain, codec, numValues: 1);

        var geomPlain = new byte[4 + wkb.Length];
        BinaryPrimitives.WriteInt32LittleEndian(geomPlain, wkb.Length);
        wkb.CopyTo(geomPlain, 4);
        var (geomOffset, geomCompSize) = WriteParquetDataPage(file, geomPlain, codec, numValues: 1);

        var footerBytes = BuildParquetFooterBytes(
            codec,
            ("id", 2, idOffset, idCompSize, (int?)null),
            ("city", 6, cityOffset, cityCompSize, (int?)0),
            ("geometry", 6, geomOffset, geomCompSize, (int?)null));

        file.Write(footerBytes);
        Span<byte> footerLen = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLen, footerBytes.Length);
        file.Write(footerLen);
        file.Write("PAR1"u8);
        return file.ToArray();
    }

    private static (long Offset, long TotalSize) WriteParquetDataPage(Stream file, byte[] plainPayload, int codec, int numValues)
    {
        var offset = file.Position;
        var encoded = codec == 2 ? GzipCompress(plainPayload) : plainPayload;

        using var hdr = new MemoryStream();
        var w = new MiniThriftCompactWriter(hdr);
        w.WriteFieldInt32(1, 0);
        w.WriteFieldInt32(2, plainPayload.Length);
        w.WriteFieldInt32(3, encoded.Length);
        w.WriteFieldStructBegin(5);
        w.WriteFieldInt32(1, numValues);
        w.WriteFieldInt32(2, 0);
        w.WriteFieldInt32(3, 3);
        w.WriteFieldInt32(4, 3);
        w.WriteStructEnd();
        w.WriteStructEnd();

        var hdrBytes = hdr.ToArray();
        file.Write(hdrBytes);
        file.Write(encoded);
        return (offset, hdrBytes.Length + encoded.Length);
    }

    private static byte[] BuildParquetFooterBytes(
        int codec,
        params (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols)
    {
        const string geoJson = """
            {"version":"1.1.0","primary_column":"geometry","columns":{"geometry":{
             "encoding":"WKB","geometry_types":["Point"],"bbox":[-158.0,21.0,-157.0,22.0],
             "crs":{"id":{"authority":"EPSG","code":4326}}}}}
            """;

        using var ms = new MemoryStream();
        var w = new MiniThriftCompactWriter(ms);
        w.WriteFieldInt32(1, 2);
        WriteFooterSchema(w, cols);
        w.WriteFieldInt64(3, 1);
        WriteFooterRowGroup(w, codec, cols);
        w.WriteFieldListBegin(5, 12, 1);
        w.PushStruct();
        w.WriteFieldString(1, "geo");
        w.WriteFieldString(2, geoJson);
        w.WriteStructEnd();
        w.WriteFieldString(6, "honua-test");
        w.WriteStructEnd();
        return ms.ToArray();
    }

    private static void WriteFooterSchema(
        MiniThriftCompactWriter w,
        (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols)
    {
        w.WriteFieldListBegin(2, 12, cols.Length + 1);
        w.PushStruct();
        w.WriteFieldString(4, "schema");
        w.WriteFieldInt32(5, cols.Length);
        w.WriteStructEnd();
        foreach (var col in cols)
        {
            w.PushStruct();
            w.WriteFieldInt32(1, col.PhysicalType);
            w.WriteFieldInt32(3, 0);
            w.WriteFieldString(4, col.Name);
            if (col.ConvertedType.HasValue)
            {
                w.WriteFieldInt32(6, col.ConvertedType.Value);
            }

            w.WriteStructEnd();
        }
    }

    private static void WriteFooterRowGroup(
        MiniThriftCompactWriter w,
        int codec,
        (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols)
    {
        w.WriteFieldListBegin(4, 12, 1);
        w.PushStruct();
        w.WriteFieldListBegin(1, 12, cols.Length);
        foreach (var col in cols)
        {
            w.PushStruct();
            w.WriteFieldStructBegin(3);
            w.WriteFieldInt32(1, col.PhysicalType);
            w.WriteFieldListBegin(3, 8, 1);
            w.WriteString(col.Name);
            w.WriteFieldInt32(4, codec);
            w.WriteFieldInt64(5, 1);
            w.WriteFieldInt64(7, col.TotalCompSize);
            w.WriteFieldInt64(9, col.DataPageOffset);
            w.WriteStructEnd();
            w.WriteStructEnd();
        }

        w.WriteFieldInt64(3, 1);
        w.WriteStructEnd();
    }

    private static byte[] GzipCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(input);
        }

        return ms.ToArray();
    }

    private sealed class MiniThriftCompactWriter(Stream stream)
    {
        private readonly Stack<short> _lastFields = new([0]);

        public void PushStruct() => _lastFields.Push(0);
        public void WriteFieldInt32(short id, int value) { WriteFieldHeader(id, 5); WriteVarUInt32((uint)((value << 1) ^ (value >> 31))); }
        public void WriteFieldInt64(short id, long value) { WriteFieldHeader(id, 6); WriteVarUInt64((ulong)((value << 1) ^ (value >> 63))); }
        public void WriteFieldString(short id, string value) { WriteFieldHeader(id, 8); WriteString(value); }
        public void WriteFieldStructBegin(short id) { WriteFieldHeader(id, 12); _lastFields.Push(0); }

        public void WriteFieldListBegin(short id, byte elemType, int count)
        {
            WriteFieldHeader(id, 9);
            if (count < 15)
            {
                stream.WriteByte((byte)((count << 4) | elemType));
            }
            else
            {
                stream.WriteByte((byte)(0xF0 | elemType));
                WriteVarUInt32((uint)count);
            }
        }

        public void WriteString(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            WriteVarUInt32((uint)bytes.Length);
            stream.Write(bytes);
        }

        public void WriteStructEnd()
        {
            stream.WriteByte(0);
            _lastFields.Pop();
        }

        private void WriteFieldHeader(short id, byte type)
        {
            var last = _lastFields.Pop();
            var delta = id - last;
            if (delta is > 0 and <= 15)
            {
                stream.WriteByte((byte)((delta << 4) | type));
            }
            else
            {
                stream.WriteByte(type);
                WriteVarUInt32((uint)((id << 1) ^ (id >> 15)));
            }

            _lastFields.Push(id);
        }

        private void WriteVarUInt32(uint v)
        {
            while (v >= 0x80)
            {
                stream.WriteByte((byte)((v & 0x7F) | 0x80));
                v >>= 7;
            }

            stream.WriteByte((byte)v);
        }

        private void WriteVarUInt64(ulong v)
        {
            while (v >= 0x80)
            {
                stream.WriteByte((byte)((v & 0x7F) | 0x80));
                v >>= 7;
            }

            stream.WriteByte((byte)v);
        }
    }
}
