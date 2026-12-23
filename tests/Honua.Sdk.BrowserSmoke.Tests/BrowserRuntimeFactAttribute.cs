// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Xunit;

namespace Honua.Sdk.BrowserSmoke.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class BrowserRuntimeFactAttribute : FactAttribute
{
    public const string EnablingVariable = "HONUA_BROWSER_RUNTIME_SMOKE";

    public BrowserRuntimeFactAttribute()
    {
        if (!IsEnabled(Environment.GetEnvironmentVariable(EnablingVariable)))
        {
            Skip = $"Set {EnablingVariable}=true to run the browser runtime validation.";
        }
    }

    private static bool IsEnabled(string? value)
        => value is not null &&
           (string.Equals(value, "1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "on", StringComparison.OrdinalIgnoreCase));
}
