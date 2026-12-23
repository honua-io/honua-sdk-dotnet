// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Field.Forms.Expressions;

internal enum MomentKind
{
    Date,
    LocalDateTime,
    Instant,
}

// Ticks instead of DateTimeOffset: a date at the edge of the calendar has no valid UTC instant in some zones.
internal readonly partial record struct FieldMoment(DateTime WallClock, TimeSpan Offset, MomentKind Kind)
{
    private static readonly string[] IsoFormats =
    [
        "yyyy-MM-dd",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd HH:mmK",
        "yyyy-MM-dd HH:mm:ss.FFFFFFFK",
    ];

    // Each names a full date with a four-digit year, so ordinary text is never read as one.
    private static readonly string[] WrittenDates =
        ["M/d/yyyy", "yyyy/M/d", "d MMM yyyy", "d MMMM yyyy", "MMM d, yyyy", "MMMM d, yyyy", "MMM d yyyy", "MMMM d yyyy"];

    private static readonly string[] WrittenTimes = ["H:mm", "H:mm:ss", "h:mm tt", "h:mm:ss tt"];

    private static readonly string[] WrittenFormats = WithOptionalTime(WrittenDates);

    public long UtcTicks => WallClock.Ticks - Offset.Ticks;

    public long UnixMilliseconds
        => (UtcTicks / TimeSpan.TicksPerMillisecond) - (DateTime.UnixEpoch.Ticks / TimeSpan.TicksPerMillisecond);

    public static bool IsIso(string text)
        => DateTime.TryParseExact(text, IsoFormats, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _);

    public static bool IsWritten(string text)
        => DateTime.TryParseExact(text, WrittenFormats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out _);

    // Four digits outside a time or an offset, or the last part of a short date such as 1/2/26.
    [GeneratedRegex("""(?<![\d.:+]|:\d{2} ?-)\d{4}(?!\d)|\d{1,2}[/.-](?:[a-z]+|\d{1,2})[/.-]\d{2}(?!\d)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Year();

    private static string[] WithOptionalTime(string[] dates)
        => [.. dates, .. dates.SelectMany(_ => WrittenTimes, (date, time) => $"{date} {time}")];

    // A value without an offset is on the clock of the supplied zone.
    public static bool TryParse(string text, TimeZoneInfo timeZone, out FieldMoment moment)
    {
        moment = default;
        if (double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out _)
            || !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind | DateTimeStyles.NoCurrentDateDefault, out var parsed))
        {
            return false;
        }

        // The runtime would complete a date without a year with the current one.
        var isTimeWithoutDate = parsed.Date == DateTime.MinValue && !IsIso(text);
        if (isTimeWithoutDate || !Year().IsMatch(text))
        {
            return false;
        }

        if (parsed.Kind == DateTimeKind.Unspecified)
        {
            moment = InZone(parsed, timeZone, text.Contains(':', StringComparison.Ordinal) ? MomentKind.LocalDateTime : MomentKind.Date);
            return true;
        }

        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant))
        {
            return false;
        }

        moment = new FieldMoment(instant.DateTime, instant.Offset, MomentKind.Instant);
        return true;
    }

    public DateTime WallClockIn(TimeZoneInfo timeZone) => Kind == MomentKind.Instant
        ? TimeZoneInfo.ConvertTime(new DateTimeOffset(WallClock, Offset), timeZone).DateTime
        : WallClock;

    // Days are counted on the calendar, so a daylight-saving change does not shift the result.
    public object AddDays(double days, TimeZoneInfo timeZone)
    {
        if (Kind == MomentKind.Instant)
        {
            return new DateTimeOffset(WallClock, Offset).AddDays(days);
        }

        var shifted = WallClock.AddDays(days);
        return Kind == MomentKind.Date && shifted.TimeOfDay == TimeSpan.Zero
            ? DateOnly.FromDateTime(shifted)
            : new DateTimeOffset(shifted, timeZone.GetUtcOffset(shifted));
    }

    public double WholeDaysSince(FieldMoment earlier, TimeZoneInfo timeZone)
    {
        var elapsedTicks = Kind == MomentKind.Instant && earlier.Kind == MomentKind.Instant
            ? UtcTicks - earlier.UtcTicks
            : WallClockIn(timeZone).Ticks - earlier.WallClockIn(timeZone).Ticks;
        return Math.Truncate(elapsedTicks / (double)TimeSpan.TicksPerDay);
    }

    private static FieldMoment InZone(DateTime wallClock, TimeZoneInfo timeZone, MomentKind kind)
        => new(wallClock, timeZone.GetUtcOffset(wallClock), kind);
}
