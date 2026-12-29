// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal sealed record PageToken(string? Value)
{
    public static Func<PageToken>? Following(string? token) => string.IsNullOrWhiteSpace(token) ? null : () => new PageToken(token);
}
