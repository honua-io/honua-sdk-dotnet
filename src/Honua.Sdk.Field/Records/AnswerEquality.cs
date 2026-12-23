// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Numerics;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Forms.Expressions;

namespace Honua.Sdk.Field.Records;

// Compares what two answers mean, so a saved and reloaded answer equals the same answer entered fresh.
internal static class AnswerEquality
{
    private const NumberStyles PlainNumber = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    public static bool AreSame(object? left, object? right)
    {
        var (canonicalLeft, canonicalRight) = (FieldValue.Canonical(left), FieldValue.Canonical(right));
        if (canonicalLeft is null || canonicalRight is null)
        {
            return canonicalLeft is null && canonicalRight is null;
        }

        if (canonicalLeft is IReadOnlyList<object?> || canonicalRight is IReadOnlyList<object?>)
        {
            return canonicalLeft is IReadOnlyList<object?> leftItems
                && canonicalRight is IReadOnlyList<object?> rightItems
                && leftItems.Count == rightItems.Count
                && leftItems.Zip(rightItems, AreSame).All(isSame => isSame);
        }

        if (DateOrTimeOrder.Compare(canonicalLeft, canonicalRight, TimeZoneInfo.Utc) is { } order)
        {
            return order == 0;
        }

        return canonicalLeft is FieldNumber || canonicalRight is FieldNumber
            ? AreSameNumber(canonicalLeft, canonicalRight)
            : string.Equals(FieldValue.Text(canonicalLeft), FieldValue.Text(canonicalRight), StringComparison.OrdinalIgnoreCase);
    }

    // Double precision merges long identifiers and decimal precision merges tiny numbers, so both must agree.
    private static bool AreSameNumber(object left, object right)
        => TryParse<double>(left, out var leftNumber)
            && TryParse<double>(right, out var rightNumber)
            && leftNumber.Equals(rightNumber)
            && TryParse<decimal>(left, out var leftDecimal) == TryParse<decimal>(right, out var rightDecimal)
            && leftDecimal == rightDecimal;

    private static bool TryParse<TNumber>(object value, out TNumber number)
        where TNumber : struct, INumberBase<TNumber>
    {
        number = default;
        var text = FieldValue.Text(value);
        return !IsPaddedCode(text) && TNumber.TryParse(text, PlainNumber, CultureInfo.InvariantCulture, out number);
    }

    private static bool IsPaddedCode(string text)
        => text.Length > 1 && text[0] == '0' && char.IsAsciiDigit(text[1]);
}
