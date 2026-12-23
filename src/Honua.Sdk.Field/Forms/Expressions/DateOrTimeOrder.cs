// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Field.Forms.Expressions;

internal static class DateOrTimeOrder
{
    private static readonly string[] TimeFormats = ["H:mm", "H:mm:ss.FFFFFFF"];

    // Null when the answers are not two dates or two times.
    public static int? Compare(object? left, object? right, TimeZoneInfo timeZone)
    {
        if (FieldValue.Canonical(left) is not string leftText || FieldValue.Canonical(right) is not string rightText)
        {
            return null;
        }

        if (AreDates(leftText, rightText)
            && FieldMoment.TryParse(leftText, timeZone, out var leftMoment)
            && FieldMoment.TryParse(rightText, timeZone, out var rightMoment))
        {
            return leftMoment.UtcTicks.CompareTo(rightMoment.UtcTicks);
        }

        return TryParseTime(leftText, out var leftTime) && TryParseTime(rightText, out var rightTime)
            ? leftTime.CompareTo(rightTime)
            : null;
    }

    private static bool AreDates(string left, string right)
        => FieldMoment.IsIso(left) || FieldMoment.IsIso(right) || (FieldMoment.IsWritten(left) && FieldMoment.IsWritten(right));

    private static bool TryParseTime(string text, out TimeOnly time)
        => TimeOnly.TryParseExact(text, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
