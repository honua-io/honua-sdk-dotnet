// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Honua.Sdk.Geometry.Tests.Vector;

internal static class ParquetTestWriter
{
    public static (long Offset, long TotalSize) WriteDataPage(
        Stream file,
        byte[] plainPayload,
        int codec,
        int numValues)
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

    public static void WriteParquetTrailer(Stream file, byte[] footerBytes)
    {
        file.Write(footerBytes);
        Span<byte> footerLen = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(footerLen, footerBytes.Length);
        file.Write(footerLen);
        file.Write("PAR1"u8);
    }

    public static void WriteFooterRowGroup(
        MiniThriftCompactWriter w,
        int codec,
        params (string Name, int PhysicalType, long DataPageOffset, long TotalCompSize, int? ConvertedType)[] cols)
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

    public static byte[] GzipCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(input);
        }

        return ms.ToArray();
    }

    internal sealed class MiniThriftCompactWriter(Stream stream)
    {
        private readonly Stack<short> _lastFields = new([0]);

        public void PushStruct() => _lastFields.Push(0);
        public void WriteFieldFalse(short id) => WriteFieldBoolean(id, false);
        public void WriteFieldBoolean(short id, bool value) => WriteFieldHeader(id, (byte)(value ? 1 : 2));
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
