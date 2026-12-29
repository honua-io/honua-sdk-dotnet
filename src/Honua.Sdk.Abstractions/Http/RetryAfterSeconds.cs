// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Abstractions.Http;

internal static class RetryAfterSeconds
{
    public static TimeSpan? Read(JsonElement error) =>
        error.ValueKind == JsonValueKind.Object
        && error.TryGetProperty("retryAfterSeconds", out var property)
        && property.ValueKind == JsonValueKind.Number
        && property.TryGetDouble(out var seconds)
            ? ToDelay(seconds)
            : null;

    // A number of seconds that no TimeSpan holds is as long as a wait can be.
    public static TimeSpan? ToDelay(double seconds) => seconds switch
    {
        >= 0 when seconds < TimeSpan.MaxValue.TotalSeconds => TimeSpan.FromSeconds(seconds),
        >= 0 when double.IsFinite(seconds) => TimeSpan.MaxValue,
        _ => null,
    };
}
