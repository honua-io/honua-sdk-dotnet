// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Honua.Sdk.Grpc.Conversion;

internal static partial class ProtoAdapter
{
    private readonly record struct CanonicalNumber(bool IsNegative, string SignificantDigits, BigInteger Exponent);

    internal static object? ToEditAttributeValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object or JsonValueKind.Array => element,
        JsonValueKind.Number => ToExactNumber(element),
        _ => UnwrapJsonValue(element),
    };

    private static object ToExactNumber(JsonElement number)
    {
        if (number.TryGetInt64(out var integer))
        {
            return integer;
        }

        var text = number.GetRawText();
        var canonical = Canonicalize(text);
        if (number.TryGetDouble(out var floating) &&
            double.IsFinite(floating) &&
            Canonicalize(floating.ToString("R", CultureInfo.InvariantCulture)) == canonical)
        {
            return floating;
        }

        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) &&
            Canonicalize(exact.ToString(CultureInfo.InvariantCulture)) == canonical)
        {
            return exact;
        }

        throw new NotSupportedException($"The number {text} has more digits or a larger range than a gRPC attribute can hold exactly.");
    }

    private static CanonicalNumber Canonicalize(string number)
    {
        var isNegative = number is ['-', ..];
        var unsigned = number.TrimStart('-');
        var exponentIndex = unsigned.IndexOfAny(['e', 'E']);
        var mantissa = exponentIndex < 0 ? unsigned : unsigned[..exponentIndex];
        var exponent = exponentIndex < 0
            ? BigInteger.Zero
            : BigInteger.Parse(unsigned[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var pointIndex = mantissa.IndexOf('.', StringComparison.Ordinal);
        var fractionLength = pointIndex < 0 ? 0 : mantissa.Length - pointIndex - 1;
        var digits = mantissa.Replace(".", string.Empty, StringComparison.Ordinal).TrimStart('0');
        var significantDigits = digits.TrimEnd('0');
        return significantDigits.Length == 0
            ? new CanonicalNumber(false, string.Empty, BigInteger.Zero)
            : new CanonicalNumber(isNegative, significantDigits, exponent - fractionLength + digits.Length - significantDigits.Length);
    }
}
