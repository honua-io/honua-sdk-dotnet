// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Catalogs;

internal static class IdSelection
{
    // A request without IDs asks the server for everything.
    public static void Require(IReadOnlyList<string>? ids)
    {
        if (ids is { Count: 0 })
        {
            throw new ArgumentException(
                "An empty list of IDs selects nothing, so there is nothing to request. Leave the list null to read everything.", nameof(ids));
        }
    }
}
