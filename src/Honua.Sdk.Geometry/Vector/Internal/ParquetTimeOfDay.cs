// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal readonly record struct ParquetTimeOfDay(ParquetTimeUnit Unit)
{
    private static readonly string[] UnitNames = ["TIME_MILLIS", "TIME_MICROS", "TIME_NANOS"];

    public static string? TypeName(int unit) => UnitNames.ElementAtOrDefault(unit - 1);

    public static ParquetTimeOfDay? FromTypeName(string? typeName)
        => Array.IndexOf(UnitNames, typeName) is >= 0 and var index ? new ParquetTimeOfDay(new ParquetTimeUnit(index + 1)) : null;

    public string Format(long stored, string columnName)
    {
        var (seconds, fraction) = Unit.Split(stored);
        return seconds is >= 0 and < ParquetTimeUnit.SecondsPerDay
            ? TimeOnly.FromTimeSpan(TimeSpan.FromSeconds(seconds)).ToString("HH:mm:ss", CultureInfo.InvariantCulture) + Unit.FormatFraction(fraction)
            : throw new InvalidDataException($"Parquet column '{columnName}' holds a time of day outside 24 hours ({stored}).");
    }
}
