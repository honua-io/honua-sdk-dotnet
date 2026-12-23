// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Geometry.Vector.Internal;

// How a column counts time since 1970: the unit, and whether the count is in UTC or on an unnamed local clock.
internal readonly record struct ParquetTimestamp(int FractionDigits, bool IsUtc)
{
    private const string LocalPrefix = "LOCAL_";
    private static readonly string[] UnitNames = ["TIMESTAMP_MILLIS", "TIMESTAMP_MICROS", "TIMESTAMP_NANOS"];

    public static string? UtcTypeName(int unit)
        => UnitNames.ElementAtOrDefault(unit - 1);

    public static string? LocalTypeName(int unit)
        => UtcTypeName(unit) is { } name ? LocalPrefix + name : null;

    public static ParquetTimestamp? FromTypeName(string? typeName)
    {
        var isUtc = typeName?.StartsWith(LocalPrefix, StringComparison.Ordinal) != true;
        var unit = Array.IndexOf(UnitNames, isUtc ? typeName : typeName![LocalPrefix.Length..]);
        return unit < 0 ? null : new ParquetTimestamp((unit + 1) * 3, isUtc);
    }

    public string Format(long stored, string columnName)
    {
        var unitsPerSecond = FractionDigits switch
        {
            3 => 1_000L,
            6 => 1_000_000L,
            _ => 1_000_000_000L,
        };
        var (seconds, fraction) = Math.DivRem(stored, unitsPerSecond);
        if (fraction < 0)
        {
            seconds--;
            fraction += unitsPerSecond;
        }

        if (seconds < DateTimeOffset.MinValue.ToUnixTimeSeconds() || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            throw new InvalidDataException($"Parquet column '{columnName}' holds a timestamp outside the years 1 to 9999 ({stored}).");
        }

        var text = DateTimeOffset.FromUnixTimeSeconds(seconds).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        var fractionText = fraction.ToString($"D{FractionDigits}", CultureInfo.InvariantCulture).TrimEnd('0');
        return text + (fractionText.Length == 0 ? string.Empty : $".{fractionText}") + (IsUtc ? "Z" : string.Empty);
    }
}
