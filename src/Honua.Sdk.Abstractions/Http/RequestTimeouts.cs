// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal readonly record struct RequestTimeouts(
    TimeSpan Silence,
    TimeSpan? Total = null,
    string SilenceSetting = "client option " + nameof(IHonuaClientOptions.Timeout),
    TimeProvider? Clock = null)
{
    public static RequestTimeouts Of(IHonuaClientOptions options) => new(options.Timeout, options.TotalTimeout);
}
