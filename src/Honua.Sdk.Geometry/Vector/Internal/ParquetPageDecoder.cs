// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal readonly record struct ParquetColumnDecodeContext(
    ParquetColumnChunkMeta Chunk,
    int RowCount,
    ParquetSchemaColumn? Schema,
    int MaxBytes)
{
    internal bool IsOptional => Schema is { IsOptional: true };
    internal bool IsUtf8 => Schema is not null && string.Equals(Schema.ConvertedType, "UTF8", StringComparison.OrdinalIgnoreCase);
}

internal static class ParquetPageDecoder
{
    internal static object?[] DecodeColumnChunk(byte[] fileBytes, ParquetColumnDecodeContext ctx)
    {
        var values = new List<object?>(ctx.RowCount);
        var chunk = ctx.Chunk;
        var startOffset = chunk.DictionaryPageOffset.HasValue && chunk.DictionaryPageOffset.Value < chunk.DataPageOffset
            ? chunk.DictionaryPageOffset.Value
            : chunk.DataPageOffset;
        var pos = checked((int)startOffset);
        var end = checked((int)Math.Min(fileBytes.LongLength, startOffset + chunk.TotalCompressedSize));
        object?[]? dictionary = null;

        while (pos < end && values.Count < ctx.RowCount)
        {
            var header = ParquetThriftFooterParser.ReadPageHeader(fileBytes.AsSpan(pos, end - pos));
            pos = checked(pos + header.HeaderLength);
            if (pos + header.CompressedSize > fileBytes.Length)
            {
                throw new InvalidDataException($"Parquet page in column '{chunk.ColumnName}' extends past end of file.");
            }

            var pageSlice = fileBytes.AsSpan(pos, header.CompressedSize);
            pos = checked(pos + header.CompressedSize);

            if (header.PageType == ParquetThriftFooterParser.PageTypeDictionaryPage)
            {
                var dictBytes = ParquetThriftFooterParser.DecompressPage(pageSlice, chunk.Codec, header.UncompressedSize, ctx.MaxBytes);
                dictionary = ReadPlainValues(dictBytes, ctx, header.NumValues);
                continue;
            }

            var remaining = Math.Min(header.NumValues, ctx.RowCount - values.Count);
            var pageValues = header.PageType == ParquetThriftFooterParser.PageTypeDataPageV2
                ? DecodeDataPageV2(pageSlice, ctx, header, remaining, dictionary)
                : DecodeDataPageV1(pageSlice, ctx, header, remaining, dictionary);
            values.AddRange(pageValues);
        }

        return [.. values];
    }

    private static object?[] DecodeDataPageV1(
        ReadOnlySpan<byte> pageSlice,
        ParquetColumnDecodeContext ctx,
        ParquetPageHeaderInfo header,
        int count,
        object?[]? dictionary)
    {
        var pageBytes = ParquetThriftFooterParser.DecompressPage(pageSlice, ctx.Chunk.Codec, header.UncompressedSize, ctx.MaxBytes);
        var span = pageBytes.AsSpan();
        bool[]? presentMask = null;
        var nonNullCount = count;

        if (ctx.IsOptional)
        {
            if (span.Length < 4)
            {
                throw new InvalidDataException("Truncated Parquet V1 definition levels.");
            }

            var defByteLen = BinaryPrimitives.ReadInt32LittleEndian(span);
            span = span[4..];
            if (defByteLen < 0 || defByteLen > span.Length)
            {
                throw new InvalidDataException("Invalid Parquet V1 definition levels length.");
            }

            presentMask = DecodeDefinitionLevelsBitWidth1(span[..defByteLen], count, out nonNullCount);
            span = span[defByteLen..];
        }

        var nonNullValues = DecodeEncodedValues(span, ctx, header.Encoding, nonNullCount, dictionary);
        return ApplyPresenceMask(presentMask, nonNullValues, count);
    }

    private static object?[] DecodeDataPageV2(
        ReadOnlySpan<byte> pageSlice,
        ParquetColumnDecodeContext ctx,
        ParquetPageHeaderInfo header,
        int count,
        object?[]? dictionary)
    {
        var levelsLen = checked(header.RepLevelsByteLen + header.DefLevelsByteLen);
        if (levelsLen > pageSlice.Length)
        {
            throw new InvalidDataException("Parquet V2 level bytes exceed page size.");
        }

        bool[]? presentMask = null;
        var nonNullCount = count;
        if (ctx.IsOptional && header.DefLevelsByteLen > 0)
        {
            var defSlice = pageSlice.Slice(header.RepLevelsByteLen, header.DefLevelsByteLen);
            presentMask = DecodeDefinitionLevelsBitWidth1(defSlice, count, out nonNullCount);
        }

        var dataBytes = ParquetThriftFooterParser.DecompressPage(
            pageSlice[levelsLen..],
            ctx.Chunk.Codec,
            Math.Max(0, header.UncompressedSize - levelsLen),
            ctx.MaxBytes);
        var nonNullValues = DecodeEncodedValues(dataBytes, ctx, header.Encoding, nonNullCount, dictionary);
        return ApplyPresenceMask(presentMask, nonNullValues, count);
    }

    private static object?[] DecodeEncodedValues(
        ReadOnlySpan<byte> data,
        ParquetColumnDecodeContext ctx,
        int encoding,
        int count,
        object?[]? dictionary)
    {
        if (count == 0)
        {
            return [];
        }

        if (encoding == ParquetThriftFooterParser.EncodingPlain)
        {
            return ReadPlainValues(data, ctx, count);
        }

        if (encoding is ParquetThriftFooterParser.EncodingRleDictionary or ParquetThriftFooterParser.EncodingPlainDictionary)
        {
            if (dictionary is null)
            {
                throw new InvalidDataException("Parquet dictionary-encoded page encountered without a dictionary page.");
            }

            return ReadDictionaryIndices(data, count, dictionary);
        }

        throw new NotSupportedException($"Parquet page encoding '{encoding}' is not supported by the built-in GeoParquet reader.");
    }

    private static object?[] ReadPlainValues(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count) => ctx.Chunk.PhysicalType switch
    {
        ParquetThriftFooterParser.TypeBoolean => ReadPlainBooleans(data, count),
        ParquetThriftFooterParser.TypeInt32 => ReadFixedWidth(data, count, 4, static s => BinaryPrimitives.ReadInt32LittleEndian(s)),
        ParquetThriftFooterParser.TypeInt64 => ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadInt64LittleEndian(s)),
        ParquetThriftFooterParser.TypeFloat => ReadFixedWidth(data, count, 4, static s => (double)BinaryPrimitives.ReadSingleLittleEndian(s)),
        ParquetThriftFooterParser.TypeDouble => ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadDoubleLittleEndian(s)),
        ParquetThriftFooterParser.TypeByteArray => ReadPlainByteArrays(data, ctx, count),
        _ => throw new NotSupportedException(
            $"Parquet physical type '{ParquetThriftFooterParser.MapPhysicalTypeName(ctx.Chunk.PhysicalType)}' is not supported."),
    };

    private static object?[] ReadPlainBooleans(ReadOnlySpan<byte> data, int count)
    {
        var result = new object?[count];
        for (var i = 0; i < count; i++)
        {
            var byteIdx = i >> 3;
            result[i] = byteIdx < data.Length && ((data[byteIdx] >> (i & 7)) & 1) != 0;
        }

        return result;
    }

    private static object?[] ReadFixedWidth(ReadOnlySpan<byte> data, int count, int width, Func<byte[], object> parser)
    {
        var result = new object?[count];
        var scratch = new byte[width];
        for (var i = 0; i < count; i++)
        {
            data.Slice(i * width, width).CopyTo(scratch);
            result[i] = parser(scratch);
        }

        return result;
    }

    private static object?[] ReadPlainByteArrays(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count)
    {
        var result = new object?[count];
        var offset = 0;
        for (var i = 0; i < count; i++)
        {
            var len = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
            offset += 4;
            var slice = data.Slice(offset, len);
            offset += len;
            result[i] = ctx.IsUtf8 ? Encoding.UTF8.GetString(slice) : slice.ToArray();
        }

        return result;
    }

    private static bool[] DecodeDefinitionLevelsBitWidth1(ReadOnlySpan<byte> rle, int count, out int nonNullCount)
    {
        var mask = new bool[count];
        nonNullCount = 0;
        var pos = 0;
        var outIdx = 0;

        while (outIdx < count && pos < rle.Length)
        {
            var header = ReadUnsignedVarint(rle, ref pos);
            if ((header & 1) == 0)
            {
                var runLen = (int)(header >> 1);
                var val = pos < rle.Length && rle[pos++] != 0;
                for (var i = 0; i < runLen && outIdx < count; i++)
                {
                    mask[outIdx++] = val;
                    if (val)
                    {
                        nonNullCount++;
                    }
                }
            }
            else
            {
                var groups = (int)(header >> 1);
                for (var g = 0; g < groups && pos < rle.Length; g++)
                {
                    var packed = rle[pos++];
                    for (var bit = 0; bit < 8 && outIdx < count; bit++)
                    {
                        var val = ((packed >> bit) & 1) != 0;
                        mask[outIdx++] = val;
                        if (val)
                        {
                            nonNullCount++;
                        }
                    }
                }
            }
        }

        return mask;
    }

    private static object?[] ReadDictionaryIndices(ReadOnlySpan<byte> data, int count, object?[] dictionary)
    {
        if (data.Length == 0)
        {
            return new object?[count];
        }

        var bitWidth = data[0];
        var pos = 1;
        var result = new object?[count];
        var outIdx = 0;
        if (bitWidth == 0)
        {
            Array.Fill(result, dictionary.Length > 0 ? dictionary[0] : null);
            return result;
        }

        var byteWidth = (bitWidth + 7) / 8;
        while (outIdx < count && pos < data.Length)
        {
            var header = ReadUnsignedVarint(data, ref pos);
            if ((header & 1) == 0)
            {
                var runLen = (int)(header >> 1);
                var index = ReadLittleEndianIndex(data, ref pos, byteWidth);
                var val = (uint)index < (uint)dictionary.Length ? dictionary[index] : null;
                for (var i = 0; i < runLen && outIdx < count; i++)
                {
                    result[outIdx++] = val;
                }
            }
            else
            {
                var groups = (int)(header >> 1);
                var totalBytes = ((groups * 8 * bitWidth) + 7) / 8;
                var bitBuffer = data.Slice(pos, Math.Min(totalBytes, data.Length - pos));
                pos += bitBuffer.Length;
                for (var i = 0; i < groups * 8 && outIdx < count; i++)
                {
                    var idx = ExtractBitPackedInt(bitBuffer, i * bitWidth, bitWidth);
                    result[outIdx++] = (uint)idx < (uint)dictionary.Length ? dictionary[idx] : null;
                }
            }
        }

        return result;
    }

    private static int ReadLittleEndianIndex(ReadOnlySpan<byte> data, ref int pos, int byteWidth)
    {
        var value = 0;
        for (var i = 0; i < byteWidth && pos < data.Length; i++)
        {
            value |= data[pos++] << (i * 8);
        }

        return value;
    }

    private static int ExtractBitPackedInt(ReadOnlySpan<byte> buffer, int bitOffset, int bitWidth)
    {
        var value = 0;
        for (var b = 0; b < bitWidth; b++)
        {
            var byteIndex = (bitOffset + b) >> 3;
            var bitIndex = (bitOffset + b) & 7;
            if (byteIndex < buffer.Length && ((buffer[byteIndex] >> bitIndex) & 1) != 0)
            {
                value |= 1 << b;
            }
        }

        return value;
    }

    private static uint ReadUnsignedVarint(ReadOnlySpan<byte> data, ref int pos)
    {
        uint result = 0;
        var shift = 0;
        while (pos < data.Length)
        {
            var b = data[pos++];
            result |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
        }

        return result;
    }

    private static object?[] ApplyPresenceMask(bool[]? mask, object?[] nonNullValues, int count)
    {
        if (mask is null)
        {
            return nonNullValues;
        }

        var result = new object?[count];
        var srcIdx = 0;
        for (var i = 0; i < count; i++)
        {
            result[i] = mask[i] && srcIdx < nonNullValues.Length ? nonNullValues[srcIdx++] : null;
        }

        return result;
    }
}
