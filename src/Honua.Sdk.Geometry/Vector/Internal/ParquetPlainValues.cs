// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;

namespace Honua.Sdk.Geometry.Vector.Internal;

// Rewrites a delta or byte-stream-split page as the plain page that holds the same values.
internal static class ParquetPlainValues
{
    public static byte[] FromByteStreamSplit(ReadOnlySpan<byte> data, int count, int width)
    {
        if (count < 0 || width <= 0)
        {
            throw new InvalidDataException($"Invalid Parquet byte-stream-split shape ({count} x {width}).");
        }

        if (data.Length < (long)count * width)
        {
            throw Truncated();
        }

        var plain = new byte[count * width];
        for (var index = 0; index < plain.Length; index++)
        {
            plain[index] = data[(index % width * count) + (index / width)];
        }

        return plain;
    }

    public static byte[] FromDeltaIntegers(ReadOnlySpan<byte> data, int count, int width)
    {
        var values = ReadDeltas(ref data, count);
        var plain = new byte[count * width];
        for (var index = 0; index < count; index++)
        {
            if (width == sizeof(int))
            {
                BinaryPrimitives.WriteInt32LittleEndian(plain.AsSpan(index * width), unchecked((int)values[index]));
            }
            else
            {
                BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(index * width), values[index]);
            }
        }

        return plain;
    }

    public static byte[] FromDeltaLengthByteArrays(ReadOnlySpan<byte> data, int count, int maxBytes)
    {
        var lengths = ReadDeltas(ref data, count);
        using var plain = new MemoryStream();
        foreach (var length in lengths)
        {
            WriteLength(plain, length, maxBytes);
            plain.Write(Take(ref data, length));
        }

        return plain.ToArray();
    }

    public static byte[] FromDeltaByteArrays(ReadOnlySpan<byte> data, int count, int maxBytes)
    {
        var prefixLengths = ReadDeltas(ref data, count);
        var suffixLengths = ReadDeltas(ref data, count);
        using var plain = new MemoryStream();
        byte[] previous = [];
        for (var index = 0; index < count; index++)
        {
            var prefixLength = prefixLengths[index];
            var suffixLength = suffixLengths[index];
            if (prefixLength < 0 || prefixLength > previous.Length || suffixLength < 0)
            {
                throw new InvalidDataException("A Parquet value repeats more bytes than the value before it has.");
            }

            if (plain.Length + prefixLength + suffixLength + sizeof(int) > maxBytes)
            {
                throw new InvalidDataException($"A Parquet page holds a negative length or more than {maxBytes} bytes.");
            }

            byte[] value = [.. previous.AsSpan(0, (int)prefixLength), .. Take(ref data, suffixLength)];
            WriteLength(plain, value.Length, maxBytes);
            plain.Write(value);
            previous = value;
        }

        return plain.ToArray();
    }

    private static long[] ReadDeltas(ref ReadOnlySpan<byte> data, int count)
    {
        var blockSize = ReadVarint(ref data);
        var miniblockCount = ReadVarint(ref data);
        var totalCount = ReadVarint(ref data);
        var value = ReadZigZag(ref data);
        if (totalCount != (ulong)count || miniblockCount == 0 || blockSize % miniblockCount != 0 || blockSize / miniblockCount % 8 != 0)
        {
            throw new InvalidDataException("The header of a Parquet delta page is not valid.");
        }

        var values = new long[count];
        var filled = 0;
        if (count > 0)
        {
            values[filled++] = value;
        }

        while (filled < count)
        {
            var minimumDelta = ReadZigZag(ref data);
            var bitWidths = Take(ref data, (long)miniblockCount);
            for (var block = 0; block < bitWidths.Length && filled < count; block++)
            {
                AddMiniblock(ref data, values, ref filled, (minimumDelta, bitWidths[block], (long)(blockSize / miniblockCount)));
            }
        }

        return values;
    }

    private static void AddMiniblock(
        ref ReadOnlySpan<byte> data, long[] values, ref int filled, (long MinimumDelta, int BitWidth, long ValueCount) block)
    {
        if (block.BitWidth > 64 || block.ValueCount is <= 0 or > int.MaxValue)
        {
            throw new InvalidDataException("The bit width of a Parquet delta page is not valid.");
        }

        var packed = Take(ref data, block.ValueCount / 8 * block.BitWidth);
        for (var index = 0; index < block.ValueCount && filled < values.Length; index++)
        {
            var delta = unchecked(block.MinimumDelta + (long)ReadBits(packed, (long)index * block.BitWidth, block.BitWidth));
            values[filled] = unchecked(values[filled - 1] + delta);
            filled++;
        }
    }

    private static ulong ReadBits(ReadOnlySpan<byte> packed, long firstBit, int bitWidth)
    {
        ulong value = 0;
        for (var bit = 0; bit < bitWidth; bit++)
        {
            var position = firstBit + bit;
            value |= (ulong)((packed[(int)(position >> 3)] >> (int)(position & 7)) & 1) << bit;
        }

        return value;
    }

    private static void WriteLength(MemoryStream plain, long length, int maxBytes)
    {
        if (length < 0 || plain.Length + length + sizeof(int) > maxBytes)
        {
            throw new InvalidDataException($"A Parquet page holds a negative length or more than {maxBytes} bytes.");
        }

        Span<byte> prefix = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, (int)length);
        plain.Write(prefix);
    }

    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> data, long length)
    {
        if (length < 0 || length > data.Length)
        {
            throw Truncated();
        }

        var taken = data[..(int)length];
        data = data[(int)length..];
        return taken;
    }

    private static long ReadZigZag(ref ReadOnlySpan<byte> data)
    {
        var value = ReadVarint(ref data);
        return (long)(value >> 1) ^ -(long)(value & 1);
    }

    private static ulong ReadVarint(ref ReadOnlySpan<byte> data)
    {
        ulong value = 0;
        for (var shift = 0; shift < 70; shift += 7)
        {
            var next = Take(ref data, 1)[0];
            value |= (ulong)(next & 0x7F) << shift;
            if ((next & 0x80) == 0)
            {
                return value;
            }
        }

        throw new InvalidDataException("A Parquet delta page holds a number longer than 64 bits.");
    }

    private static InvalidDataException Truncated() => new("A Parquet page ends before its last value.");
}
