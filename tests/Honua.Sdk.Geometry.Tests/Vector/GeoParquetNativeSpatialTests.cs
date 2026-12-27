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

public sealed class GeoParquetNativeSpatialTests
{
    [Fact]
    public async Task GeoParquet_ReadMetadataAsync_SeekableStreamReadsOnlyHeaderAndFooterAndParsesNativeSpatialTypes()
    {
        var payload = BuildNativeSpatialParquet(
            logicalFieldId: 23,
            crs: "OGC:CRS84",
            algorithm: 4,
            geoJson: null,
            paddingDataBytes: 65536);

        using var tracked = new TrackingSeekableStream(payload);
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(tracked);
        Assert.Equal(1, metadata.RowCount);
        var geogCol = Assert.Single(metadata.Columns, c => c.Name == "geom");
        Assert.Equal("GEOGRAPHY", geogCol.ConvertedType);
        Assert.Equal("OGC:CRS84", geogCol.Crs);
        Assert.Equal("KARNEY", geogCol.EdgeAlgorithm);
        Assert.True(tracked.TotalBytesRead < 4096, $"Expected footer-only read (<4096 bytes), but read {tracked.TotalBytesRead} bytes.");

        var geometryPayload = BuildNativeSpatialParquet(
            logicalFieldId: 22,
            crs: "EPSG:3857",
            algorithm: null,
            geoJson: null);
        using var geomStream = new MemoryStream(geometryPayload);
        var geomMetadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(geomStream);
        var geomCol = Assert.Single(geomMetadata.Columns, c => c.Name == "geom");
        Assert.Equal("GEOMETRY", geomCol.ConvertedType);
        Assert.Equal("EPSG:3857", geomCol.Crs);
        Assert.Null(geomCol.EdgeAlgorithm);
    }

    private static byte[] BuildNativeSpatialParquet(
        short logicalFieldId,
        string? crs,
        int? algorithm,
        string? geoJson,
        int codec = 0,
        int paddingDataBytes = 0)
    {
        using var file = new MemoryStream();
        file.Write("PAR1"u8);

        if (paddingDataBytes > 0)
        {
            file.Write(new byte[paddingDataBytes]);
        }

        var (geomOffset, geomCompSize) = WriteGeometryDataPage(file, codec);
        var footerBytes = BuildNativeSpatialFooter(logicalFieldId, crs, algorithm, geoJson, codec, geomOffset, geomCompSize);
        WriteParquetTrailer(file, footerBytes);
        return file.ToArray();
    }

    private static (long Offset, long TotalSize) WriteGeometryDataPage(Stream file, int codec)
    {
        var wkb = new WKBWriter().Write(new Point(-157.8583, 21.3069));
        var geomPlain = new byte[4 + wkb.Length];
        BinaryPrimitives.WriteInt32LittleEndian(geomPlain, wkb.Length);
        wkb.CopyTo(geomPlain, 4);
        return WriteParquetDataPage(file, geomPlain, codec, numValues: 1);
    }

    private static byte[] BuildNativeSpatialFooter(
        short logicalFieldId,
        string? crs,
        int? algorithm,
        string? geoJson,
        int codec,
        long geomOffset,
        long geomCompSize)
    {
        using var footer = new MemoryStream();
        var w = new MiniThriftCompactWriter(footer);
        w.WriteFieldInt32(1, 2);
        WriteNativeSpatialSchema(w, logicalFieldId, crs, algorithm);
        w.WriteFieldInt64(3, 1);
        WriteFooterRowGroup(w, codec, geomOffset, geomCompSize);
        if (geoJson is not null)
        {
            WriteKeyValueMetadata(w, "geo", geoJson);
        }

        w.WriteStructEnd();
        return footer.ToArray();
    }

    private static void WriteNativeSpatialSchema(
        MiniThriftCompactWriter w,
        short logicalFieldId,
        string? crs,
        int? algorithm)
    {
        w.WriteFieldListBegin(2, 12, 2);
        w.PushStruct();
        w.WriteFieldString(4, "schema");
        w.WriteFieldInt32(5, 1);
        w.WriteStructEnd();
        w.PushStruct();
        w.WriteFieldInt32(1, 6);
        w.WriteFieldInt32(3, 0);
        w.WriteFieldString(4, "geom");
        w.WriteFieldStructBegin(10);
        w.WriteFieldStructBegin(logicalFieldId);
        if (crs is not null)
        {
            w.WriteFieldString(1, crs);
        }

        if (algorithm.HasValue)
        {
            w.WriteFieldInt32(2, algorithm.Value);
        }

        w.WriteStructEnd();
        w.WriteStructEnd();
        w.WriteStructEnd();
    }

    private static void WriteFooterRowGroup(
        MiniThriftCompactWriter w,
        int codec,
        long geomOffset,
        long geomCompSize)
    {
        w.WriteFieldListBegin(4, 12, 1);
        w.PushStruct();
        w.WriteFieldListBegin(1, 12, 1);
        w.PushStruct();
        w.WriteFieldStructBegin(3);
        w.WriteFieldInt32(1, 6);
        w.WriteFieldListBegin(3, 8, 1);
        w.WriteString("geom");
        w.WriteFieldInt32(4, codec);
        w.WriteFieldInt64(5, 1);
        w.WriteFieldInt64(7, geomCompSize);
        w.WriteFieldInt64(9, geomOffset);
        w.WriteStructEnd();
        w.WriteStructEnd();
        w.WriteFieldInt64(3, 1);
        w.WriteStructEnd();
    }

    private static void WriteKeyValueMetadata(MiniThriftCompactWriter w, string key, string value)
    {
        w.WriteFieldListBegin(5, 12, 1);
        w.PushStruct();
        w.WriteFieldString(1, key);
        w.WriteFieldString(2, value);
        w.WriteStructEnd();
    }

    private static void WriteParquetTrailer(Stream file, byte[] footerBytes)
    {
        file.Write(footerBytes);
        Span<byte> footerLen = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLen, footerBytes.Length);
        file.Write(footerLen);
        file.Write("PAR1"u8);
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

    private static byte[] GzipCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(input);
        }

        return ms.ToArray();
    }

    private sealed class TrackingSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data, writable: false);

        public long TotalBytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position { get => _inner.Position; set => _inner.Position = value; }
        public override void Flush() => _inner.Flush();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = _inner.Read(buffer, offset, count);
            TotalBytesRead += read;
            return read;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = _inner.Read(buffer.Span);
            TotalBytesRead += read;
            return ValueTask.FromResult(read);
        }

        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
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
