// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Field.Forms.Expressions;

/// <summary>Sets the clock and time zone used by form rules that work with dates.</summary>
public sealed record ExpressionEvaluationOptions
{
    /// <summary>Clock read by <c>today()</c> and <c>now()</c>, defaulting to the system clock.</summary>
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Time zone of <c>today()</c> and of answers without an offset, defaulting to the clock's local time zone.</summary>
    public TimeZoneInfo? TimeZone { get; init; }

    internal TimeProvider Clock => TimeProvider ?? TimeProvider.System;

    internal TimeZoneInfo EffectiveTimeZone => TimeZone ?? Clock.LocalTimeZone;
}
