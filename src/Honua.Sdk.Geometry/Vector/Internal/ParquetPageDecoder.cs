// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal readonly record struct ParquetColumnDecodeContext(
    ParquetColumnChunkMeta Chunk,
    int RowCount,
    ParquetSchemaColumn? Schema,
    int MaxBytes)
{
    internal ParquetDecimalType? Decimal => Schema?.Decimal;
    internal int FixedLength => Schema?.FixedLength ?? 0;
    internal int MaximumDefinitionLevel => Schema?.Path.MaximumDefinitionLevel ?? 0;
    internal bool IsText => Schema?.ConvertedType is
        ParquetThriftFooterParser.TextTypeName or ParquetThriftFooterParser.EnumTypeName or ParquetThriftFooterParser.JsonTypeName;
    internal bool IsDate => Schema is not null && string.Equals(Schema.ConvertedType, ParquetThriftFooterParser.DateTypeName, StringComparison.OrdinalIgnoreCase);
    internal ParquetTimestamp? Timestamp => ParquetTimestamp.FromTypeName(Schema?.ConvertedType);
    internal ParquetTimeOfDay? TimeOfDay => ParquetTimeOfDay.FromTypeName(Schema?.ConvertedType);
    internal bool IsUnsignedInt32 => Schema is not null && string.Equals(Schema.ConvertedType, "UINT_32", StringComparison.OrdinalIgnoreCase);
    internal bool IsUnsignedInt64 => Schema is not null && string.Equals(Schema.ConvertedType, "UINT_64", StringComparison.OrdinalIgnoreCase);
}

internal static class ParquetPageDecoder
{
    private const int MaximumIndexBits = 32;

    internal static object?[] DecodeColumnChunk(byte[] fileBytes, ParquetColumnDecodeContext ctx)
    {
        var values = new List<object?>(ctx.RowCount);
        var chunk = ctx.Chunk;
        if (ctx.Schema is { Path.IsRepeated: true })
        {
            throw new NotSupportedException(
                $"Parquet column '{chunk.ColumnName}' holds a list in every row, which the built-in GeoParquet reader cannot read.");
        }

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
            if (header.CompressedSize < 0 || header.NumValues < 0 || header.CompressedSize > fileBytes.Length - pos)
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

        return values.Count == ctx.RowCount
            ? [.. values]
            : throw new InvalidDataException($"Parquet column '{chunk.ColumnName}' holds {values.Count} values for {ctx.RowCount} rows.");
    }

    private static object?[] DecodeDataPageV1(ReadOnlySpan<byte> pageSlice, PageDecodeInput input)
    {
        var pageBytes = ParquetThriftFooterParser.DecompressPage(
            pageSlice,
            input.Context.Chunk.Codec,
            input.Header.UncompressedSize,
            input.Context.MaxBytes);
        var span = pageBytes.AsSpan();
        bool[]? presentFlags = null;
        var nonNullCount = input.Count;

        if (input.Context.MaximumDefinitionLevel > 0)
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

            presentFlags = ReadPresentFlags(span[..defByteLen], input, out nonNullCount);
            span = span[defByteLen..];
        }

        var nonNullValues = DecodeEncodedValues(span, input, nonNullCount);
        return ExpandPresenceFlags(presentFlags, nonNullValues, input.Count);
    }

    private static object?[] DecodeDataPageV2(ReadOnlySpan<byte> pageSlice, PageDecodeInput input)
    {
        if (input.Header.RepLevelsByteLen < 0 || input.Header.DefLevelsByteLen < 0)
        {
            throw new InvalidDataException("Parquet V2 level byte lengths cannot be negative.");
        }

        var levelsLen = checked(input.Header.RepLevelsByteLen + input.Header.DefLevelsByteLen);
        if (levelsLen > pageSlice.Length)
        {
            throw new InvalidDataException("Parquet V2 level bytes exceed page size.");
        }

        bool[]? presentFlags = null;
        var nonNullCount = input.Count;
        if (input.Context.MaximumDefinitionLevel > 0 && input.Header.DefLevelsByteLen > 0)
        {
            var defSlice = pageSlice.Slice(input.Header.RepLevelsByteLen, input.Header.DefLevelsByteLen);
            presentFlags = ReadPresentFlags(defSlice, input, out nonNullCount);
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
            ParquetThriftFooterParser.TypeFixedLengthByteArray => input.Context.FixedLength,
            _ => 0,
        };
        if ((long)count * Math.Max(width, sizeof(int)) > maxBytes)
        {
            throw new InvalidDataException($"A Parquet page of column '{input.Context.Chunk.ColumnName}' holds more than {maxBytes} bytes.");
        }

        return (input.Header.Encoding, width) switch
        {
            (ParquetThriftFooterParser.EncodingDeltaBinaryPacked, > 0)
                when input.Context.Chunk.PhysicalType is ParquetThriftFooterParser.TypeInt32 or ParquetThriftFooterParser.TypeInt64 =>
                ParquetPlainValues.FromDeltaIntegers(data, count, width),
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
        var flags = DecodeRuns(runs, count, bitWidth: 1);
        return Array.ConvertAll<int, object?>(flags, static flag => flag != 0);
    }

    private static InvalidDataException TruncatedBooleans() => new("Truncated Parquet run-length booleans.");

    private static object?[] ReadPlainValues(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count) => ctx.Chunk.PhysicalType switch
    {
        _ when ctx.Decimal is { Scale: var scale } => ReadPlainDecimals(data, ctx, count, scale),
        ParquetThriftFooterParser.TypeBoolean => ReadPlainBooleans(data, count),
        ParquetThriftFooterParser.TypeInt32 when ctx.IsDate => ReadPlainDates(data, ctx, count),
        ParquetThriftFooterParser.TypeInt32 when ctx.TimeOfDay is { } time =>
            ReadFixedWidth(data, count, 4, s => time.Format(BinaryPrimitives.ReadInt32LittleEndian(s), ctx.Chunk.ColumnName)),
        ParquetThriftFooterParser.TypeInt32 => ctx.IsUnsignedInt32
            ? ReadFixedWidth(data, count, 4, static s => BinaryPrimitives.ReadUInt32LittleEndian(s))
            : ReadFixedWidth(data, count, 4, static s => BinaryPrimitives.ReadInt32LittleEndian(s)),
        ParquetThriftFooterParser.TypeInt64 when ctx.Timestamp is { } timestamp =>
            ReadFixedWidth(data, count, 8, s => timestamp.Format(BinaryPrimitives.ReadInt64LittleEndian(s), ctx.Chunk.ColumnName)),
        ParquetThriftFooterParser.TypeInt64 when ctx.TimeOfDay is { } time =>
            ReadFixedWidth(data, count, 8, s => time.Format(BinaryPrimitives.ReadInt64LittleEndian(s), ctx.Chunk.ColumnName)),
        ParquetThriftFooterParser.TypeInt96 =>
            ReadFixedWidth(data, count, ParquetTimestamp.Int96Width, s => ParquetTimestamp.FormatInt96(s, ctx.Chunk.ColumnName)),
        ParquetThriftFooterParser.TypeInt64 => ctx.IsUnsignedInt64
            ? ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadUInt64LittleEndian(s))
            : ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadInt64LittleEndian(s)),
        ParquetThriftFooterParser.TypeFloat => ReadFixedWidth(data, count, 4, static s => (double)BinaryPrimitives.ReadSingleLittleEndian(s)),
        ParquetThriftFooterParser.TypeDouble => ReadFixedWidth(data, count, 8, static s => BinaryPrimitives.ReadDoubleLittleEndian(s)),
        ParquetThriftFooterParser.TypeByteArray when ctx.IsText =>
            Array.ConvertAll(ReadPlainByteArrays(data, count), static value => (object?)Encoding.UTF8.GetString((byte[])value!)),
        ParquetThriftFooterParser.TypeByteArray => ReadPlainByteArrays(data, count),
        _ => throw UnsupportedPhysicalType(ctx),
    };

    private static object?[] ReadPlainDecimals(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count, int scale)
        => ctx.Chunk.PhysicalType switch
        {
            _ when scale < 0 => throw new NotSupportedException(
                $"The decimals of column '{ctx.Chunk.ColumnName}' have the negative scale {scale}, which is not supported."),
            ParquetThriftFooterParser.TypeFixedLengthByteArray when ctx.FixedLength <= 0 => throw new InvalidDataException(
                $"The decimals of column '{ctx.Chunk.ColumnName}' have a fixed length that the file does not give."),
            ParquetThriftFooterParser.TypeInt32 =>
                ReadFixedWidth(data, count, 4, s => new ParquetDecimal(BinaryPrimitives.ReadInt32LittleEndian(s), scale)),
            ParquetThriftFooterParser.TypeInt64 =>
                ReadFixedWidth(data, count, 8, s => new ParquetDecimal(BinaryPrimitives.ReadInt64LittleEndian(s), scale)),
            ParquetThriftFooterParser.TypeFixedLengthByteArray =>
                ReadFixedWidth(data, count, ctx.FixedLength, s => ParquetDecimal.FromBigEndian(s, scale)),
            ParquetThriftFooterParser.TypeByteArray =>
                Array.ConvertAll(ReadPlainByteArrays(data, count), value => (object?)ParquetDecimal.FromBigEndian((byte[])value!, scale)),
            _ => throw UnsupportedPhysicalType(ctx),
        };

    private static NotSupportedException UnsupportedPhysicalType(ParquetColumnDecodeContext ctx)
        => new($"Parquet physical type '{ParquetThriftFooterParser.MapPhysicalTypeName(ctx.Chunk.PhysicalType)}' of column '{ctx.Chunk.ColumnName}' is not supported.");

    private static object?[] ReadPlainDates(ReadOnlySpan<byte> data, ParquetColumnDecodeContext ctx, int count)
    {
        var columnName = ctx.Chunk.ColumnName;
        return ReadFixedWidth(data, count, 4, s => FormatDate(BinaryPrimitives.ReadInt32LittleEndian(s), columnName));
    }

    private static string FormatDate(int daysSinceUnixEpoch, string columnName)
    {
        var dayNumber = (long)DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber + daysSinceUnixEpoch;
        return dayNumber >= DateOnly.MinValue.DayNumber && dayNumber <= DateOnly.MaxValue.DayNumber
            ? DateOnly.FromDayNumber((int)dayNumber).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : throw new InvalidDataException(
                $"Parquet column '{columnName}' holds a date outside the years 1 to 9999 ({daysSinceUnixEpoch} days from 1970-01-01).");
    }

    internal static object?[] ReadPlainBooleans(ReadOnlySpan<byte> data, int count)
    {
        RequireBytes(data, ((long)count + 7) / 8);
        var result = new object?[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = ((data[i >> 3] >> (i & 7)) & 1) != 0;
        }

        return result;
    }

    private static void RequireBytes(ReadOnlySpan<byte> data, long needed)
    {
        if (needed < 0 || needed > data.Length)
        {
            throw new InvalidDataException($"A Parquet page holds {data.Length} bytes of values instead of at least {needed}.");
        }
    }

    internal static object?[] ReadFixedWidth(ReadOnlySpan<byte> data, int count, int width, Func<byte[], object> parser)
    {
        RequireBytes(data, (long)count * width);
        var result = new object?[count];
        var scratch = new byte[width];
        for (var i = 0; i < count; i++)
        {
            data.Slice(i * width, width).CopyTo(scratch);
            result[i] = parser(scratch);
        }

        return result;
    }

    internal static object?[] ReadPlainByteArrays(ReadOnlySpan<byte> data, int count)
    {
        RequireBytes(data, (long)count * sizeof(int));
        var result = new object?[count];
        var offset = 0;
        for (var i = 0; i < count; i++)
        {
            RequireBytes(data[offset..], sizeof(int));
            var len = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
            offset += sizeof(int);
            RequireBytes(data[offset..], len);
            var slice = data.Slice(offset, len);
            offset += len;
            result[i] = slice.ToArray();
        }

        return result;
    }

    private static bool[] ReadPresentFlags(ReadOnlySpan<byte> definitionLevels, PageDecodeInput input, out int presentCount)
    {
        var present = input.Context.MaximumDefinitionLevel;
        var levels = DecodeRuns(definitionLevels, input.Count, bitWidth: BitOperations.Log2((uint)present) + 1);
        var flags = Array.ConvertAll(levels, level => level == present);
        presentCount = flags.Count(static flag => flag);
        return flags;
    }

    internal static object?[] ReadDictionaryIndices(ReadOnlySpan<byte> data, int count, object?[] dictionary)
    {
        if (data.IsEmpty || data[0] > MaximumIndexBits)
        {
            throw new InvalidDataException("A Parquet page of dictionary indices does not start with a valid bit width.");
        }

        var bitWidth = data[0];
        var indices = bitWidth == 0 ? new int[count] : DecodeRuns(data[1..], count, bitWidth);
        return Array.ConvertAll(indices, index => (uint)index < (uint)dictionary.Length
            ? dictionary[index]
            : throw new InvalidDataException($"A Parquet page names entry {(uint)index} of a dictionary with {dictionary.Length} entries."));
    }

    private static int[] DecodeRuns(ReadOnlySpan<byte> data, int count, int bitWidth)
    {
        var values = new int[count];
        var pos = 0;
        var decoded = 0;
        var valueWidth = (bitWidth + 7) / 8;
        while (decoded < count && pos < data.Length)
        {
            var header = ReadUnsignedVarint(data, ref pos);
            var isRepeatedValue = (header & 1) == 0;
            if (isRepeatedValue)
            {
                if (data.Length - pos < valueWidth)
                {
                    break;
                }

                var runLength = (int)Math.Min(header >> 1, (uint)(count - decoded));
                values.AsSpan(decoded, runLength).Fill(ReadLittleEndianIndex(data, ref pos, valueWidth));
                decoded += runLength;
                continue;
            }

            var packed = data.Slice(pos, (int)Math.Min((long)(header >> 1) * bitWidth, data.Length - pos));
            pos += packed.Length;
            var packedCount = Math.Min(packed.Length * 8L / bitWidth, count - decoded);
            for (var i = 0; i < packedCount; i++)
            {
                values[decoded++] = ExtractBitPackedInt(packed, i * bitWidth, bitWidth);
            }
        }

        return decoded == count
            ? values
            : throw new InvalidDataException($"A run-length encoded Parquet page holds {decoded} values instead of {count}.");
    }

    private static int ReadLittleEndianIndex(ReadOnlySpan<byte> data, ref int pos, int byteWidth)
    {
        var value = 0;
        for (var i = 0; i < byteWidth; i++)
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
            if (shift == 28 && b > 0x0F)
            {
                throw new InvalidDataException("Parquet RLE varint header overflows 32 bits.");
            }

            result |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
        }

        return result;
    }

    private static object?[] ExpandPresenceFlags(ReadOnlySpan<bool> presenceFlags, object?[] nonNullValues, int count)
    {
        if (presenceFlags.IsEmpty)
        {
            return nonNullValues;
        }

        var result = new object?[count];
        var srcIdx = 0;
        for (var i = 0; i < count; i++)
        {
            result[i] = presenceFlags[i] && srcIdx < nonNullValues.Length ? nonNullValues[srcIdx++] : null;
        }

        return result;
    }

    private readonly record struct PageDecodeInput(
        ParquetColumnDecodeContext Context,
        ParquetPageHeaderInfo Header,
        int Count,
        object?[]? Dictionary);
}
