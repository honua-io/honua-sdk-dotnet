// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class ColumnValue
{
    public static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => ReadNumber(value.GetRawText()),
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => value.GetRawText(),
    };

    // A decimal keeps 28 decimal places, so a smaller number would lose digits.
    private const double SmallestExactDecimal = 1e-10;

    // A tenth of a microsecond is the last digit that TimeOnly holds, and it would round a longer text up to the next day.
    private const int LongestTimeOfDay = 16;

    public static object ReadNumber(string text)
    {
        var approximate = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        var hasExactValue = decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) &&
            (approximate == 0 || Math.Abs(approximate) >= SmallestExactDecimal);
        return hasExactValue ? exact : approximate;
    }

    public static int Compare(object left, object right) => (left, right) switch
    {
        (decimal first, decimal second) => first.CompareTo(second),
        (decimal or double, decimal or double) => ToDouble(left).CompareTo(ToDouble(right)),
        (string first, string second) => Math.Sign(string.CompareOrdinal(first, second)),
        (bool first, bool second) => first.CompareTo(second),
        (DateTimeOffset, _) or (_, DateTimeOffset) => ReadTime(left).CompareTo(ReadTime(right)),
        (TimeOnly, _) or (_, TimeOnly) => ReadTimeOfDay(left).CompareTo(ReadTimeOfDay(right)),
        _ => throw new ArgumentException(
            $"The value '{left}' of type {left.GetType().Name} cannot be compared with '{right}' of type {right.GetType().Name}."),
    };

    public static DateTimeOffset ReadTime(object value) => value switch
    {
        DateTimeOffset time => time,
        string text when DateTimeOffset.TryParse(
            text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) => time,
        _ => throw new ArgumentException($"The value '{value}' is not a date or time, and its meaning as one is not known."),
    };

    public static TimeOnly ReadTimeOfDay(object value) => value switch
    {
        TimeOnly time => time,
        string text when TimeOnly.TryParse(text.AsSpan(0, Math.Min(text.Length, LongestTimeOfDay)), CultureInfo.InvariantCulture, out var time) => time,
        _ => throw new ArgumentException($"The value '{value}' is not a time of day such as '12:30:45'."),
    };

    private static double ToDouble(object value)
        => value is decimal exact ? (double)exact : (double)value;
}
