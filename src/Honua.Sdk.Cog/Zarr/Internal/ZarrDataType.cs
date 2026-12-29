// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Cog.Zarr.Internal;

internal static class ZarrDataType
{
    private const int BitsPerByte = 8;
    private const int BytesPerUnicodeCharacter = 4;

    // Null when the size of the type is not known.
    public static int? ElementSize(ZarrArrayMetadata metadata)
        => metadata.Format == ZarrFormatVersion.V2
            ? NumPyElementSize(metadata.DataType, RawType(metadata, "dtype"))
            : metadata.DataType is { } name
                ? NamedElementSize(name)
                : ConfiguredElementSize(RawType(metadata, "data_type"));

    private static JsonElement RawType(ZarrArrayMetadata metadata, string property)
        => metadata.RawMetadata.ValueKind == JsonValueKind.Object && metadata.RawMetadata.TryGetProperty(property, out var type)
            ? type
            : default;

    private static int? NumPyElementSize(string? name, JsonElement structure)
        => name is not null ? NumPyElementSize(name)
            : structure.ValueKind == JsonValueKind.Array ? StructureSize(structure)
            : null;

    // A NumPy type is a byte order, a kind and a size, and a time type adds its unit, as in "<M8[ns]".
    private static int? NumPyElementSize(string type)
    {
        const int kindPosition = 1;
        var size = TrailingNumber(type.Split('[')[0]);
        if (type.Length > kindPosition && type[kindPosition] == 'U')
        {
            return size is { } s && (long)s * BytesPerUnicodeCharacter <= int.MaxValue
                ? s * BytesPerUnicodeCharacter
                : null;
        }

        return size;
    }

    private static int? StructureSize(JsonElement fields)
        => fields.EnumerateArray().Aggregate((int?)0, static (size, field) => CheckedAdd(size, FieldSize(field)));

    // A field is its name, its type and, for a field that is an array, its shape.
    private static int? FieldSize(JsonElement field)
    {
        const int typePosition = 1;
        const int shapePosition = 2;
        if (field.ValueKind != JsonValueKind.Array || field.GetArrayLength() <= typePosition)
        {
            return null;
        }

        var type = field[typePosition];
        var size = NumPyElementSize(type.ValueKind == JsonValueKind.String ? type.GetString() : null, type);
        return field.GetArrayLength() > shapePosition ? CheckedMultiply(size, ElementCount(field[shapePosition])) : size;
    }

    private static int? ElementCount(JsonElement shape)
        => shape.ValueKind == JsonValueKind.Array
            ? shape.EnumerateArray().Aggregate((int?)1, static (count, extent) => CheckedMultiply(count, ReadNumber(extent)))
            : ReadNumber(shape);

    private static int? CheckedAdd(int? left, int? right)
        => left is { } a && right is { } b && (long)a + b <= int.MaxValue && (long)a + b >= 0 ? a + b : null;

    private static int? CheckedMultiply(int? left, int? right)
        => left is { } a && right is { } b && a >= 0 && b >= 0 && (long)a * b <= int.MaxValue ? a * b : null;

    private static int? NamedElementSize(string name) => name switch
    {
        "bool" or "int8" or "uint8" => 1,
        "int16" or "uint16" or "float16" or "bfloat16" => 2,
        "int32" or "uint32" or "float32" or "complex32" or "complex_float16" or "complex_bfloat16" => 4,
        "int64" or "uint64" or "float64" or "complex64" or "complex_float32" => 8,
        "complex128" or "complex_float64" => 16,
        ['r', .. var bits] when TrailingNumber(bits) is { } count && bits.All(char.IsAsciiDigit) => count / BitsPerByte,
        _ => null,
    };

    private static int? ConfiguredElementSize(JsonElement type)
    {
        if (type.ValueKind != JsonValueKind.Object || !type.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return name.GetString() switch
        {
            "numpy.datetime64" or "numpy.timedelta64" => sizeof(long),
            "fixed_length_utf32" or "null_terminated_bytes" or "raw_bytes" => ReadLengthInBytes(type),
            { } plain => NamedElementSize(plain),
            null => null,
        };
    }

    private static int? ReadLengthInBytes(JsonElement type)
        => type.TryGetProperty("configuration", out var configuration)
            && configuration.ValueKind == JsonValueKind.Object
            && configuration.TryGetProperty("length_bytes", out var length)
                ? ReadNumber(length)
                : null;

    private static int? ReadNumber(JsonElement element)
        => element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number) ? number : null;

    private static int? TrailingNumber(string type)
        => int.TryParse(type[type.TrimEnd("0123456789".ToCharArray()).Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;
}
