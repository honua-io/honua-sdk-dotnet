// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Cog.Exceptions;

namespace Honua.Sdk.Cog.Internal;

internal static class CogDocumentReader
{
    public static T Interpret<T>(Func<T> read, string errorCode, string problem)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException
            or FormatException or NotSupportedException or OverflowException or KeyNotFoundException
            or ArgumentException or IndexOutOfRangeException)
        {
            throw new HonuaCogException(
                errorCode, $"{problem}: {ex.Message}", new HonuaCogErrorDetails { InnerException = ex });
        }
    }
}
