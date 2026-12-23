// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.OData.Internal;

namespace Honua.Sdk.OgcFeatures.Internal;

internal static class ResponseLocation
{
    internal static Uri? Read(HttpResponseMessage response)
        => ReadHeader(response, "Location")
            ?? ODataUriBuilder.ParseRelativeOrHttpUri(response.Headers.Location?.OriginalString);

    internal static Uri? ReadHeader(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues(name, out var values)
            ? ODataUriBuilder.ParseRelativeOrHttpUri(values.FirstOrDefault())
            : null;

    internal static string? ReadItemId(HttpResponseMessage response)
    {
        if (Read(response) is not { } location)
        {
            return null;
        }

        var path = location.OriginalString.Split('?', '#')[0].TrimEnd('/');
        var lastSegment = path.Split('/')[^1];
        return lastSegment is "" or "items" ? null : Uri.UnescapeDataString(lastSegment);
    }
}
