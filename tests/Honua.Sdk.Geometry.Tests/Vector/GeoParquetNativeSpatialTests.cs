// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using Xunit;
using MiniThriftCompactWriter = Honua.Sdk.Geometry.Tests.Vector.ParquetTestWriter.MiniThriftCompactWriter;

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
        ParquetTestWriter.WriteParquetTrailer(file, footerBytes);
        return file.ToArray();
    }

    private static (long Offset, long TotalSize) WriteGeometryDataPage(Stream file, int codec)
    {
        var wkb = new WKBWriter().Write(new Point(-157.8583, 21.3069));
        var geomPlain = new byte[4 + wkb.Length];
        BinaryPrimitives.WriteInt32LittleEndian(geomPlain, wkb.Length);
        wkb.CopyTo(geomPlain, 4);
        return ParquetTestWriter.WriteDataPage(file, geomPlain, codec, numValues: 1);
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
        ParquetTestWriter.WriteFooterRowGroup(w, codec, ("geom", 6, geomOffset, geomCompSize, null));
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

    private static void WriteKeyValueMetadata(MiniThriftCompactWriter w, string key, string value)
    {
        w.WriteFieldListBegin(5, 12, 1);
        w.PushStruct();
        w.WriteFieldString(1, key);
        w.WriteFieldString(2, value);
        w.WriteStructEnd();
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
}
