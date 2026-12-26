// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class SnappyDecoder
{
    private const int TagLiteral = 0;
    private const int TagCopy1 = 1;
    private const int TagCopy2 = 2;

    internal static byte[] Decompress(ReadOnlySpan<byte> input, int expectedSize, int maxBytes)
    {
        if (expectedSize < 0 || expectedSize > maxBytes)
        {
            throw new InvalidDataException($"Snappy block declares {expectedSize} bytes, exceeding limit of {maxBytes}.");
        }

        var pos = 0;
        var declared = ReadVarint32(input, ref pos);
        if (declared != (uint)expectedSize)
        {
            throw new InvalidDataException($"Snappy block header declares {declared} bytes instead of {expectedSize}.");
        }

        var buffer = new OutputBuffer(expectedSize);
        while (pos < input.Length)
        {
            var tag = input[pos++];
            var kind = tag & 0x03;
            if (kind == TagLiteral)
            {
                var length = ReadLiteralLength(input, tag >> 2, ref pos);
                buffer.CopyLiteral(input, ref pos, length);
            }
            else
            {
                var (offset, length) = ReadCopySpec(input, tag, kind, ref pos);
                buffer.CopyBackReference(offset, length);
            }
        }

        return buffer.Finish();
    }

    private static uint ReadVarint32(ReadOnlySpan<byte> input, ref int pos)
    {
        uint result = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            if (pos >= input.Length)
            {
                throw new InvalidDataException("Truncated Snappy length varint.");
            }

            var b = input[pos++];
            if (shift == 28 && b > 0x0F)
            {
                throw new InvalidDataException("Snappy length varint overflows 32 bits.");
            }

            result |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return result;
            }
        }

        throw new InvalidDataException("Invalid Snappy length varint.");
    }

    private static int ReadLiteralLength(ReadOnlySpan<byte> input, int code, ref int pos)
    {
        if (code < 60)
        {
            return code + 1;
        }

        var extraBytes = code - 59;
        if (pos + extraBytes > input.Length)
        {
            throw new InvalidDataException("Truncated Snappy literal length.");
        }

        uint value = 0;
        for (var i = 0; i < extraBytes; i++)
        {
            value |= (uint)input[pos++] << (i * 8);
        }

        return value < int.MaxValue
            ? (int)(value + 1)
            : throw new InvalidDataException("Snappy literal length overflows supported bounds.");
    }

    private static (int Offset, int Length) ReadCopySpec(ReadOnlySpan<byte> input, byte tag, int kind, ref int pos)
    {
        if (kind == TagCopy1)
        {
            if (pos >= input.Length)
            {
                throw new InvalidDataException("Truncated Snappy 1-byte copy.");
            }

            var length = ((tag >> 2) & 0x07) + 4;
            var offset = ((tag & 0xE0) << 3) | input[pos++];
            return (offset, length);
        }

        var length2 = (tag >> 2) + 1;
        var offsetBytes = kind == TagCopy2 ? 2 : 4;
        if (pos + offsetBytes > input.Length)
        {
            throw new InvalidDataException("Truncated Snappy copy offset.");
        }

        uint offset2 = 0;
        for (var i = 0; i < offsetBytes; i++)
        {
            offset2 |= (uint)input[pos++] << (i * 8);
        }

        return offset2 <= int.MaxValue
            ? ((int)offset2, length2)
            : throw new InvalidDataException("Snappy copy offset overflows supported bounds.");
    }

    private struct OutputBuffer(int expectedSize)
    {
        private readonly byte[] _data = new byte[expectedSize];
        private int _pos;

        internal void CopyLiteral(ReadOnlySpan<byte> input, ref int pos, int length)
        {
            if (length < 0 || length > input.Length - pos || length > _data.Length - _pos)
            {
                throw new InvalidDataException("Snappy literal extends past input or output bounds.");
            }

            input.Slice(pos, length).CopyTo(_data.AsSpan(_pos, length));
            pos += length;
            _pos += length;
        }

        internal void CopyBackReference(int offset, int length)
        {
            if (offset <= 0 || offset > _pos || length < 0 || length > _data.Length - _pos)
            {
                throw new InvalidDataException("Snappy copy offset or length is out of bounds.");
            }

            for (var i = 0; i < length; i++)
            {
                _data[_pos] = _data[_pos - offset];
                _pos++;
            }
        }

        internal readonly byte[] Finish()
            => _pos == _data.Length
                ? _data
                : throw new InvalidDataException($"Snappy block produced {_pos} bytes instead of {_data.Length}.");
    }
}
