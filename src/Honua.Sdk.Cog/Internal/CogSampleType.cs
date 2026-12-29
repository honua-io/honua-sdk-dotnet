// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;

namespace Honua.Sdk.Cog.Internal;

internal delegate double CogSampleReader(ReadOnlySpan<byte> sample);

internal delegate void CogSampleWriter(Span<byte> sample, double value);

internal sealed record CogSampleType(int Size, CogSampleReader Read, CogSampleWriter Write)
{
    internal bool IsInteger { get; private init; }

    private double Minimum { get; init; } = double.NegativeInfinity;

    private double Maximum { get; init; } = double.PositiveInfinity;

    internal static CogSampleType For(string pixelType) => pixelType switch
    {
        "uint8" => Integer(new(1, static s => s[0], static (s, v) => s[0] = (byte)v), byte.MinValue, byte.MaxValue),
        "int8" => Integer(new(1, static s => (sbyte)s[0], static (s, v) => s[0] = unchecked((byte)(sbyte)v)), sbyte.MinValue, sbyte.MaxValue),
        "uint16" => Integer(
            new(2, static s => BinaryPrimitives.ReadUInt16LittleEndian(s), static (s, v) => BinaryPrimitives.WriteUInt16LittleEndian(s, (ushort)v)),
            ushort.MinValue,
            ushort.MaxValue),
        "int16" => Integer(
            new(2, static s => BinaryPrimitives.ReadInt16LittleEndian(s), static (s, v) => BinaryPrimitives.WriteInt16LittleEndian(s, (short)v)),
            short.MinValue,
            short.MaxValue),
        "uint32" => Integer(
            new(4, static s => BinaryPrimitives.ReadUInt32LittleEndian(s), static (s, v) => BinaryPrimitives.WriteUInt32LittleEndian(s, (uint)v)),
            uint.MinValue,
            uint.MaxValue),
        "int32" => Integer(
            new(4, static s => BinaryPrimitives.ReadInt32LittleEndian(s), static (s, v) => BinaryPrimitives.WriteInt32LittleEndian(s, (int)v)),
            int.MinValue,
            int.MaxValue),
        "float32" => new(4, static s => BinaryPrimitives.ReadSingleLittleEndian(s), static (s, v) => BinaryPrimitives.WriteSingleLittleEndian(s, (float)v)),
        "float64" => new(8, static s => BinaryPrimitives.ReadDoubleLittleEndian(s), static (s, v) => BinaryPrimitives.WriteDoubleLittleEndian(s, v)),
        _ => throw new ArgumentOutOfRangeException(nameof(pixelType), pixelType, "Unknown pixel type."),
    };

    // Returns null when no sample of this type can hold the value.
    internal double? ParseNoData(string? text)
    {
        if (!TryParseNumber(text?.Trim(), out var value))
        {
            return null;
        }

        if (IsInteger)
        {
            return double.IsInteger(value) && value >= Minimum && value <= Maximum ? value : null;
        }

        Span<byte> stored = stackalloc byte[Size];
        Write(stored, value);
        var storedValue = Read(stored);
        return double.IsFinite(value) && !double.IsFinite(storedValue) ? null : storedValue;
    }

    private static CogSampleType Integer(CogSampleType type, double minimum, double maximum)
        => type with { IsInteger = true, Minimum = minimum, Maximum = maximum };

    private static bool TryParseNumber(string? text, out double value)
    {
        double? infinity = text?.ToUpperInvariant() switch
        {
            "INF" or "+INF" => double.PositiveInfinity,
            "-INF" => double.NegativeInfinity,
            _ => null,
        };
        value = infinity ?? 0;
        return infinity.HasValue || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
