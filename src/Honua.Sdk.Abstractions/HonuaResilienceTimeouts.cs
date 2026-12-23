// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions;

/// <summary>Splits a client's Timeout into the limits of one attempt and of the circuit breaker.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class HonuaResilienceTimeouts
{
    private static readonly TimeSpan ShortestAttempt = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan ShortestSampling = TimeSpan.FromMilliseconds(500);

    // Two attempts fit in the budget, and the circuit breaker needs a window of at least two attempts.
    private const double AttemptFraction = 0.45;
    private const double SamplingFraction = 0.95;

    /// <summary>Returns the time that one attempt may take to answer, so that a second attempt still fits.</summary>
    public static TimeSpan AttemptTimeout(TimeSpan totalTimeout) =>
        LongerOf(totalTimeout * AttemptFraction, ShortestAttempt);

    /// <summary>Returns the window in which the circuit breaker counts failures.</summary>
    public static TimeSpan SamplingDuration(TimeSpan totalTimeout) =>
        LongerOf(totalTimeout * SamplingFraction, ShortestSampling);

    private static TimeSpan LongerOf(TimeSpan first, TimeSpan second) => first > second ? first : second;
}
