// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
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
    internal bool IsDate => Schema is not null && string.Equals(Schema.ConvertedType, ParquetThriftFooterParser.DateTypeName, StringComparison.OrdinalIgnoreCase);
    internal ParquetTimestamp? Timestamp => ParquetTimestamp.FromTypeName(Schema?.ConvertedType);
    internal bool IsUnsignedInt32 => Schema is not null && string.Equals(Schema.ConvertedType, "UINT_32", StringComparison.OrdinalIgnoreCase);
    internal bool IsUnsignedInt64 => Schema is not null && string.Equals(Schema.ConvertedType, "UINT_64", StringComparison.OrdinalIgnoreCase);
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
            var input = new PageDecodeInput(ctx, header, remaining, dictionary);
            var pageValues = header.PageType == ParquetThriftFooterParser.PageTypeDataPageV2
                ? DecodeDataPageV2(pageSlice, input)
                : DecodeDataPageV1(pageSlice, input);
            values.AddRange(pageValues);
        }

        return [.. values];
    }

    private static object?[] DecodeDataPageV1(ReadOnlySpan<byte> pageSlice, PageDecodeInput input)
    {
        var pageBytes = ParquetThriftFooterParser.DecompressPage(
            pageSlice,
            input.Context.Chunk.Codec,
            input.Header.UncompressedSize,
            input.Context.MaxBytes);
        var span = pageBytes.AsSpan();
        byte[]? presentFlags = null;
        var nonNullCount = input.Count;

        if (input.Context.IsOptional)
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

            presentFlags = DecodeDefinitionLevelsBitWidth1(span[..defByteLen], input.Count, out nonNullCount);
            span = span[defByteLen..];
        }

        var nonNullValues = DecodeEncodedValues(span, input, nonNullCount);
        return ExpandPresenceFlags(presentFlags, nonNullValues, input.Count);
    }

    private static object?[] DecodeDataPageV2(ReadOnlySpan<byte> pageSlice, PageDecodeInput input)
    {
        var levelsLen = checked(input.Header.RepLevelsByteLen + input.Header.DefLevelsByteLen);
        if (levelsLen > pageSlice.Length)
        {
            throw new InvalidDataException("Parquet V2 level bytes exceed page size.");
        }

        byte[]? presentFlags = null;
        var nonNullCount = input.Count;
        if (input.Context.IsOptional && input.Header.DefLevelsByteLen > 0)
        {
            var defSlice = pageSlice.Slice(input.Header.RepLevelsByteLen, input.Header.DefLevelsByteLen);
            presentFlags = DecodeDefinitionLevelsBitWidth1(defSlice, input.Count, out nonNullCount);
        }

        var effectiveCodec = input.Header.IsCompressed
            ? input.Context.Chunk.Codec
            : ParquetThriftFooterParser.CodecUncompressed;
        var dataBytes = ParquetThriftFooterParser.DecompressPage(
            pageSlice[levelsLen..],
            effectiveCodec,
            Math.Max(0, input.Header.UncompressedSize - levelsLen),
            input.Context.MaxBytes);
        var nonNullValues = DecodeEncodedValues(dataBytes, input, nonNullCount);
        return ExpandPresenceFlags(presentFlags, nonNullValues, input.Count);
    }

    private static object?[] DecodeEncodedValues(ReadOnlySpan<byte> data, PageDecodeInput input, int count)
    {
        if (count == 0)
        {
            return [];
        }

        return input.Header.Encoding switch
        {
            ParquetThriftFooterParser.EncodingPlain => ReadPlainValues(data, input.Context, count),
            ParquetThriftFooterParser.EncodingRleDictionary or ParquetThriftFooterParser.EncodingPlainDictionary =>
                ReadDictionaryIndices(
                    data,
                    count,
                    input.Dictionary ?? throw new InvalidDataException(
                        "Parquet dictionary-encoded page encountered without a dictionary page.")),
            ParquetThriftFooterParser.EncodingRle when input.Context.Chunk.PhysicalType == ParquetThriftFooterParser.TypeBoolean =>
                ReadRunLengthBooleans(data, count),
            _ => ReadPlainValues(ToPlainPage(data, input, count), input.Context, count),
        };
    }

    private static byte[] ToPlainPage(ReadOnlySpan<byte> data, PageDecodeInput input, int count)
    {
        var maxBytes = input.Context.MaxBytes;
        var width = input.Context.Chunk.PhysicalType switch
        {
            ParquetThriftFooterParser.TypeInt32 or ParquetThriftFooterParser.TypeFloat => 4,
            ParquetThriftFooterParser.TypeInt64 or ParquetThriftFooterParser.TypeDouble => 8,
            _ => 0,
        };
        if ((long)count * Math.Max(width, sizeof(int)) > maxBytes)
        {
            throw new InvalidDataException($"A Parquet page of column '{input.Context.Chunk.ColumnName}' holds more than {maxBytes} bytes.");
        }

        return (input.Header.Encoding, width) switch
        {
            (ParquetThriftFooterParser.EncodingDeltaBinaryPacked, > 0) => ParquetPlainValues.FromDeltaIntegers(data, count, width),
            (ParquetThriftFooterParser.EncodingByteStreamSplit, > 0) => ParquetPlainValues.FromByteStreamSplit(data, count, width),
            (ParquetThriftFooterParser.EncodingDeltaLengthByteArray, 0) =>
                ParquetPlainValues.FromDeltaLengthByteArrays(data, count, maxBytes),
            (ParquetThriftFooterParser.EncodingDeltaByteArray, 0) => ParquetPlainValues.FromDeltaByteArrays(data, count, maxBytes),
            _ => throw new NotSupportedException(
                $"Parquet page encoding '{input.Header.Encoding}' of column '{input.Context.Chunk.ColumnName}' is not supported by the built-in GeoParquet reader."),
        };
    }

    internal static object?[] ReadRunLengthBooleans(ReadOnlySpan<byte> data, int count)
    {
        if (data.Length < sizeof(int) || BinaryPrimitives.ReadUInt32LittleEndian(data) > (uint)(data.Length - sizeof(int)))
        {
            throw TruncatedBooleans();
        }

        var runs = data.Slice(sizeof(int), BinaryPrimitives.ReadInt32LittleEndian(data));
        var (flags, decodedCount) = DecodeSingleBitRuns(runs, count);
        if (decodedCount < count)
        {
            throw TruncatedBooleans();
        }

        return Array.ConvertAll<byte, object?>(flags, static flag => flag != 0);
    }

    private static InvalidDataException TruncatedBooleans() => new("Truncated Parquet run-length booleans.");

    private static object?[] ReadPlainValues(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count) => ctx.Chunk.PhysicalType switch
    {
        ParquetThriftFooterParser.TypeBoolean => ReadPlainBooleans(data, count),
        ParquetThriftFooterParser.TypeInt32 when ctx.IsDate => ReadPlainDates(data, ctx, count),
        ParquetThriftFooterParser.TypeInt32 => ctx.IsUnsignedInt32
            ? ReadFixedWidth(data, count, 4, static s => BinaryPrimitives.ReadUInt32LittleEndian(s))
            : ReadFixedWidth(data, count, 4, static s => BinaryPrimitives.ReadInt32LittleEndian(s)),
        ParquetThriftFooterParser.TypeInt64 when ctx.Timestamp is { } timestamp
            => ReadPlainTimestamps(data, (timestamp, ctx.Chunk.ColumnName), count),
        ParquetThriftFooterParser.TypeInt64 => ctx.IsUnsignedInt64
            ? ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadUInt64LittleEndian(s))
            : ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadInt64LittleEndian(s)),
        ParquetThriftFooterParser.TypeFloat => ReadFixedWidth(data, count, 4, static s => (double)BinaryPrimitives.ReadSingleLittleEndian(s)),
        ParquetThriftFooterParser.TypeDouble => ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadDoubleLittleEndian(s)),
        ParquetThriftFooterParser.TypeByteArray => ReadPlainByteArrays(data, ctx, count),
        _ => throw new NotSupportedException(
            $"Parquet physical type '{ParquetThriftFooterParser.MapPhysicalTypeName(ctx.Chunk.PhysicalType)}' is not supported."),
    };

    private static object?[] ReadPlainDates(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count)
    {
        var columnName = ctx.Chunk.ColumnName;
        return ReadFixedWidth(data, count, 4, s => FormatDate(BinaryPrimitives.ReadInt32LittleEndian(s), columnName));
    }

    private static object?[] ReadPlainTimestamps(ReadOnlySpan<byte> data, (ParquetTimestamp Timestamp, string Name) column, int count)
        => ReadFixedWidth(data, count, 8, s => column.Timestamp.Format(BinaryPrimitives.ReadInt64LittleEndian(s), column.Name));

    private static string FormatDate(int daysSinceUnixEpoch, string columnName)
    {
        var dayNumber = (long)DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber + daysSinceUnixEpoch;
        return dayNumber >= DateOnly.MinValue.DayNumber && dayNumber <= DateOnly.MaxValue.DayNumber
            ? DateOnly.FromDayNumber((int)dayNumber).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : throw new InvalidDataException(
                $"Parquet column '{columnName}' holds a date outside the years 1 to 9999 ({daysSinceUnixEpoch} days from 1970-01-01).");
    }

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

    private static byte[] DecodeDefinitionLevelsBitWidth1(ReadOnlySpan<byte> rle, int count, out int nonNullCount)
    {
        var (flags, _) = DecodeSingleBitRuns(rle, count);
        nonNullCount = flags.Count(static flag => flag != 0);
        return flags;
    }

    private static (byte[] Flags, int DecodedCount) DecodeSingleBitRuns(ReadOnlySpan<byte> rle, int count)
    {
        var flags = new byte[count];
        var pos = 0;
        var outIdx = 0;

        while (outIdx < count && pos < rle.Length)
        {
            var header = ReadUnsignedVarint(rle, ref pos);
            var isRepeatedValue = (header & 1) == 0;
            if (isRepeatedValue)
            {
                if (pos == rle.Length)
                {
                    break;
                }

                var runLength = (int)Math.Min(header >> 1, (uint)(count - outIdx));
                flags.AsSpan(outIdx, runLength).Fill((byte)(rle[pos++] != 0 ? 1 : 0));
                outIdx += runLength;
                continue;
            }

            var groups = (int)(header >> 1);
            for (var g = 0; g < groups && pos < rle.Length; g++)
            {
                var packed = rle[pos++];
                for (var bit = 0; bit < 8 && outIdx < count; bit++)
                {
                    flags[outIdx++] = (byte)((packed >> bit) & 1);
                }
            }
        }

        return (flags, outIdx);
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

    private static object?[] ExpandPresenceFlags(byte[]? presenceFlags, object?[] nonNullValues, int count)
    {
        if (presenceFlags is null)
        {
            return nonNullValues;
        }

        var result = new object?[count];
        var srcIdx = 0;
        for (var i = 0; i < count; i++)
        {
            result[i] = presenceFlags[i] != 0 && srcIdx < nonNullValues.Length ? nonNullValues[srcIdx++] : null;
        }

        return result;
    }

    private readonly record struct PageDecodeInput(
        ParquetColumnDecodeContext Context,
        ParquetPageHeaderInfo Header,
        int Count,
        object?[]? Dictionary);
}
