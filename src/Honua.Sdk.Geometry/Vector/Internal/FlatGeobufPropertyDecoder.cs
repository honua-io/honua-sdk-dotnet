// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class FlatGeobufPropertyDecoder
{
    internal static Dictionary<string, JsonElement> DecodeProperties(
        ReadOnlySpan<byte> properties,
        IReadOnlyList<FlatGeobufColumn> columns)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var offset = 0;
        while (offset + 2 <= properties.Length)
        {
            var columnIndex = BinaryPrimitives.ReadUInt16LittleEndian(properties[offset..]);
            offset += 2;
            if (columnIndex >= columns.Count)
            {
                throw new InvalidDataException($"FlatGeobuf property column index {columnIndex} exceeds column count {columns.Count}.");
            }

            var column = columns[columnIndex];
            result[column.Name] = ReadPropertyValue(properties, ref offset, column.Type);
        }

        return result;
    }

    private static JsonElement ReadPropertyValue(ReadOnlySpan<byte> data, ref int offset, FlatGeobufColumnType type) => type switch
    {
        FlatGeobufColumnType.Utf8String or FlatGeobufColumnType.DateTime => CreateStringElement(ReadLengthPrefixedUtf8(data, ref offset)),
        FlatGeobufColumnType.Json => ParseJsonValue(ReadLengthPrefixedUtf8(data, ref offset)),
        FlatGeobufColumnType.Binary => CreateStringElement(Convert.ToBase64String(ReadLengthPrefixedBytes(data, ref offset))),
        _ => ReadNumericOrBoolProperty(data, ref offset, type),
    };

    private static JsonElement ReadNumericOrBoolProperty(ReadOnlySpan<byte> data, ref int offset, FlatGeobufColumnType type)
    {
        var size = type switch
        {
            FlatGeobufColumnType.Int8 or FlatGeobufColumnType.UInt8 or FlatGeobufColumnType.Boolean => 1,
            FlatGeobufColumnType.Int16 or FlatGeobufColumnType.UInt16 => 2,
            FlatGeobufColumnType.Int32 or FlatGeobufColumnType.UInt32 or FlatGeobufColumnType.Float32 => 4,
            FlatGeobufColumnType.Int64 or FlatGeobufColumnType.UInt64 or FlatGeobufColumnType.Float64 => 8,
            _ => throw new InvalidDataException($"Unsupported FlatGeobuf column type '{type}'."),
        };

        EnsureRemaining(data, offset, size);
        var slice = data.Slice(offset, size);
        offset += size;
        return type switch
        {
            FlatGeobufColumnType.Int8 => CreateNumberElement((sbyte)slice[0]),
            FlatGeobufColumnType.UInt8 => CreateNumberElement(slice[0]),
            FlatGeobufColumnType.Boolean => ParseJsonLiteral(slice[0] != 0 ? "true" : "false"),
            FlatGeobufColumnType.Int16 => CreateNumberElement(BinaryPrimitives.ReadInt16LittleEndian(slice)),
            FlatGeobufColumnType.UInt16 => CreateNumberElement(BinaryPrimitives.ReadUInt16LittleEndian(slice)),
            FlatGeobufColumnType.Int32 => CreateNumberElement(BinaryPrimitives.ReadInt32LittleEndian(slice)),
            FlatGeobufColumnType.UInt32 => CreateNumberElement(BinaryPrimitives.ReadUInt32LittleEndian(slice)),
            FlatGeobufColumnType.Int64 => CreateNumberElement(BinaryPrimitives.ReadInt64LittleEndian(slice)),
            FlatGeobufColumnType.UInt64 => CreateNumberElement(BinaryPrimitives.ReadUInt64LittleEndian(slice)),
            FlatGeobufColumnType.Float32 => CreateDoubleElement(BinaryPrimitives.ReadSingleLittleEndian(slice)),
            FlatGeobufColumnType.Float64 => CreateDoubleElement(BinaryPrimitives.ReadDoubleLittleEndian(slice)),
            _ => throw new InvalidDataException($"Unsupported FlatGeobuf column type '{type}'."),
        };
    }

    private static string ReadLengthPrefixedUtf8(ReadOnlySpan<byte> data, ref int offset)
        => Encoding.UTF8.GetString(ReadLengthPrefixedBytes(data, ref offset));

    private static ReadOnlySpan<byte> ReadLengthPrefixedBytes(ReadOnlySpan<byte> data, ref int offset)
    {
        EnsureRemaining(data, offset, 4);
        var len = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        if (len > (uint)(data.Length - offset))
        {
            throw new InvalidDataException("FlatGeobuf length-prefixed property extends past buffer bounds.");
        }

        var slice = data.Slice(offset, (int)len);
        offset += (int)len;
        return slice;
    }

    private static void EnsureRemaining(ReadOnlySpan<byte> data, int offset, int required)
    {
        if (required < 0 || required > data.Length - offset)
        {
            throw new InvalidDataException("Unexpected end of FlatGeobuf property buffer.");
        }
    }

    private static JsonElement CreateNumberElement(long value)
    {
        using var ms = new MemoryStream(24);
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteNumberValue(value);
        }

        using var doc = JsonDocument.Parse(ms.GetBuffer().AsMemory(0, (int)ms.Length));
        return doc.RootElement.Clone();
    }

    private static JsonElement CreateNumberElement(ulong value)
    {
        using var ms = new MemoryStream(24);
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteNumberValue(value);
        }

        using var doc = JsonDocument.Parse(ms.GetBuffer().AsMemory(0, (int)ms.Length));
        return doc.RootElement.Clone();
    }

    private static JsonElement CreateDoubleElement(double value)
    {
        using var ms = new MemoryStream(32);
        using (var writer = new Utf8JsonWriter(ms))
        {
            if (double.IsFinite(value))
            {
                writer.WriteNumberValue(value);
            }
            else
            {
                writer.WriteNullValue();
            }
        }

        using var doc = JsonDocument.Parse(ms.GetBuffer().AsMemory(0, (int)ms.Length));
        return doc.RootElement.Clone();
    }

    private static JsonElement ParseJsonLiteral(string literal)
    {
        using var doc = JsonDocument.Parse(literal);
        return doc.RootElement.Clone();
    }

    private static JsonElement CreateStringElement(string value)
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
        {
            writer.WriteStringValue(value);
        }

        using var doc = JsonDocument.Parse(ms.GetBuffer().AsMemory(0, (int)ms.Length));
        return doc.RootElement.Clone();
    }

    private static JsonElement ParseJsonValue(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return CreateStringElement(json);
        }
    }
}
