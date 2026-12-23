// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Cog.Internal;

internal static class CogResponseHeaders
{
    internal static string? ReadHeader(HttpResponseMessage response, string name)
    {
        if (response.Content.Headers.TryGetValues(name, out var contentValues))
        {
            return contentValues.FirstOrDefault();
        }

        return response.Headers.TryGetValues(name, out var headerValues)
            ? headerValues.FirstOrDefault()
            : null;
    }

    internal static string? ReadValidator(HttpResponseMessage response)
        => response.Headers.ETag?.ToString()
            ?? ReadHeader(response, "ETag")
            ?? ReadHeader(response, "Last-Modified");
}
