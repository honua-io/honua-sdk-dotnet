// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class PagingArguments
{
    public static int? RequirePositive(int? value, string propertyName)
        => value is null or > 0
            ? value
            : throw new ArgumentOutOfRangeException(propertyName, value, "The value must be positive.");
}
