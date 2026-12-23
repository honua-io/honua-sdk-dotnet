// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Field.Forms.Expressions;

internal sealed class EvaluationScope
{
    private const double NumericEqualityTolerance = 1e-9;
    private static readonly string[] TimeFormats = ["HH:mm", "HH:mm:ss.FFFFFFF"];

    private readonly IReadOnlyDictionary<string, object?> _values;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _timeZone;

    public EvaluationScope(IReadOnlyDictionary<string, object?> values, ExpressionEvaluationOptions options)
    {
        _values = values;
        _clock = options.Clock;
        _timeZone = options.EffectiveTimeZone;
    }

    public DateTimeOffset Now => _clock.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, _timeZone).DateTime);

    public object? ValueOf(string name) => _values.TryGetValue(name, out var value) ? value : null;

    public static bool ToBoolean(object? value) => FieldValue.Canonical(value) switch
    {
        null => false,
        bool flag => flag,
        FieldNumber number => number.Value != 0,
        string text => bool.TryParse(text, out var parsed) ? parsed : text.Length > 0,
        _ => !FieldValue.IsMissing(value),
    };

    public bool TryToNumber(object? value, out double number)
    {
        if (FieldValue.TryToNumber(value, out number))
        {
            return true;
        }

        switch (FieldValue.Canonical(value))
        {
            case bool flag:
                number = flag ? 1 : 0;
                return true;
            case string text when FieldMoment.IsIso(text) && FieldMoment.TryParse(text, _timeZone, out var moment):
                number = moment.UnixMilliseconds;
                return true;
            default:
                return false;
        }
    }

    public bool AreEqual(object? left, object? right)
    {
        var (canonicalLeft, canonicalRight) = (FieldValue.Canonical(left), FieldValue.Canonical(right));
        if (canonicalLeft is null || canonicalRight is null)
        {
            return canonicalLeft is null && canonicalRight is null;
        }

        if (canonicalLeft is bool || canonicalRight is bool)
        {
            return ToBoolean(canonicalLeft) == ToBoolean(canonicalRight);
        }

        if (CompareDatesOrTimes(canonicalLeft, canonicalRight) is { } order)
        {
            return order == 0;
        }

        return TryToNumber(canonicalLeft, out var leftNumber) && TryToNumber(canonicalRight, out var rightNumber)
            ? Math.Abs(leftNumber - rightNumber) < NumericEqualityTolerance
            : string.Equals(FieldValue.Text(canonicalLeft), FieldValue.Text(canonicalRight), StringComparison.Ordinal);
    }

    public int? Compare(object? left, object? right)
    {
        var (canonicalLeft, canonicalRight) = (FieldValue.Canonical(left), FieldValue.Canonical(right));
        if (canonicalLeft is null || canonicalRight is null)
        {
            return null;
        }

        if (CompareDatesOrTimes(canonicalLeft, canonicalRight) is { } order)
        {
            return order;
        }

        return TryToNumber(canonicalLeft, out var leftNumber) && TryToNumber(canonicalRight, out var rightNumber)
            ? leftNumber.CompareTo(rightNumber)
            : string.Compare(FieldValue.Text(canonicalLeft), FieldValue.Text(canonicalRight), StringComparison.Ordinal);
    }

    public double? DaysBetween(object? later, object? earlier)
        => TryToMoment(later, out var end) && TryToMoment(earlier, out var start)
            ? end.WholeDaysSince(start, _timeZone)
            : null;

    public object? AddDays(object? date, object? days)
    {
        if (!TryToMoment(date, out var moment) || !TryToNumber(days, out var count))
        {
            return null;
        }

        try
        {
            return moment.AddDays(count, _timeZone);
        }
        catch (ArgumentException)
        {
            throw new ExpressionEvaluationException("add-days() result is outside the supported date range.");
        }
    }

    public static bool IsText(object? value) => FieldValue.Canonical(value) is string text && !FieldMoment.IsIso(text);

    private bool TryToMoment(object? value, out FieldMoment moment)
    {
        moment = default;
        return FieldValue.Canonical(value) is string text && FieldMoment.TryParse(text, _timeZone, out moment);
    }

    private int? CompareDatesOrTimes(object left, object right)
    {
        if (left is not string leftText || right is not string rightText)
        {
            return null;
        }

        if ((FieldMoment.IsIso(leftText) || FieldMoment.IsIso(rightText))
            && FieldMoment.TryParse(leftText, _timeZone, out var leftMoment)
            && FieldMoment.TryParse(rightText, _timeZone, out var rightMoment))
        {
            return leftMoment.UtcTicks.CompareTo(rightMoment.UtcTicks);
        }

        return TryParseTime(leftText, out var leftTime) && TryParseTime(rightText, out var rightTime)
            ? leftTime.CompareTo(rightTime)
            : null;
    }

    private static bool TryParseTime(string text, out TimeOnly time)
        => TimeOnly.TryParseExact(text, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
