// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Grpc.Conversion;

// A database can store values that the .NET type cannot hold, such as the date "infinity" or a decimal with 30 digits.
// These methods return such a value as the server sent it, so that the rest of the row stays readable.
internal static partial class ProtoAdapter
{
    private static readonly long MinimumInstant = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();
    private static readonly long MaximumInstant = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    private static object ReadInstant(long epochMilliseconds)
        => epochMilliseconds >= MinimumInstant && epochMilliseconds <= MaximumInstant
            ? DateTimeOffset.FromUnixTimeMilliseconds(epochMilliseconds).UtcDateTime
            : epochMilliseconds;

    private static object ReadDate(string text)
        => DateOnly.TryParseExact(text, "yyyy'-'MM'-'dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : text;

    // .NET reads 24:00:00, the last moment of a day, as 00:00:00.
    private static object ReadTime(string text)
        => TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var time) && !text.StartsWith("24:", StringComparison.Ordinal) ? time : text;

    private static object ReadTimestampOffset(string text)
        => DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var timestamp) ? timestamp : text;

    private static object ReadDecimal(string text)
        => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
            Canonicalize(number.ToString(CultureInfo.InvariantCulture)) == Canonicalize(text)
                ? number
                : text;
}
