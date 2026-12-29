// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;

namespace Honua.Sdk.Geometry.Vector.Internal;

// How a column counts time since 1970: the unit, and whether the count is in UTC or on an unnamed local clock.
internal readonly record struct ParquetTimestamp(ParquetTimeUnit Unit, bool IsUtc)
{
    public const string Int96TypeName = "INT96";
    public const int Int96Width = 12;

    private const long JulianDayOfUnixEpoch = 2_440_588;
    private const string LocalPrefix = "LOCAL_";
    private static readonly string[] UnitNames = ["TIMESTAMP_MILLIS", "TIMESTAMP_MICROS", "TIMESTAMP_NANOS"];

    public static string? UtcTypeName(int unit)
        => UnitNames.ElementAtOrDefault(unit - 1);

    public static string? LocalTypeName(int unit)
        => UtcTypeName(unit) is { } name ? LocalPrefix + name : null;

    public static ParquetTimestamp? FromTypeName(string? typeName)
    {
        var isUtc = typeName?.StartsWith(LocalPrefix, StringComparison.Ordinal) != true;
        var index = Array.IndexOf(UnitNames, isUtc ? typeName : typeName![LocalPrefix.Length..]);
        return index < 0 ? null : new ParquetTimestamp(new ParquetTimeUnit(index + 1), isUtc);
    }

    public string Format(long stored, string columnName) => Format(Unit.Split(stored), columnName);

    // INT96 holds the nanoseconds of the day and then the Julian day, and the file does not say in which zone.
    public static string FormatInt96(ReadOnlySpan<byte> stored, string columnName)
    {
        var unit = ParquetTimeUnit.Nanoseconds;
        var (seconds, fraction) = unit.Split(BinaryPrimitives.ReadInt64LittleEndian(stored));
        var days = (long)BinaryPrimitives.ReadInt32LittleEndian(stored[sizeof(long)..]) - JulianDayOfUnixEpoch;
        return new ParquetTimestamp(unit, IsUtc: false).Format((seconds + (days * ParquetTimeUnit.SecondsPerDay), fraction), columnName);
    }

    private string Format((long Seconds, long Fraction) time, string columnName)
    {
        if (time.Seconds < DateTimeOffset.MinValue.ToUnixTimeSeconds() || time.Seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            throw new InvalidDataException(
                $"Parquet column '{columnName}' holds a timestamp outside the years 1 to 9999 ({time.Seconds} seconds from 1970-01-01).");
        }

        var text = DateTimeOffset.FromUnixTimeSeconds(time.Seconds).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        return text + Unit.FormatFraction(time.Fraction) + (IsUtc ? "Z" : string.Empty);
    }
}
