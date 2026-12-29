// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Geometry.Vector.Internal;

// The members of the Parquet TimeUnit union: 1 is milliseconds, 2 is microseconds and 3 is nanoseconds.
internal readonly record struct ParquetTimeUnit(int Member)
{
    public const long SecondsPerDay = 24 * 60 * 60;

    public static ParquetTimeUnit Nanoseconds => new(3);

    private long PerSecond => Member switch
    {
        1 => 1_000L,
        2 => 1_000_000L,
        _ => 1_000_000_000L,
    };

    public (long Seconds, long Fraction) Split(long count)
    {
        var (seconds, fraction) = Math.DivRem(count, PerSecond);
        return fraction < 0 ? (seconds - 1, fraction + PerSecond) : (seconds, fraction);
    }

    public string FormatFraction(long fraction)
    {
        var digits = fraction.ToString($"D{Member * 3}", CultureInfo.InvariantCulture).TrimEnd('0');
        return digits.Length == 0 ? string.Empty : $".{digits}";
    }
}
