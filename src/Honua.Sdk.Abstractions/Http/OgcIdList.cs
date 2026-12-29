// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class OgcIdList
{
    private const char Separator = ',';

    // Servers split the decoded parameter, so escaping the comma inside an ID does not keep the ID whole.
    public static string Format(IReadOnlyList<string> ids)
        => ids.FirstOrDefault(HoldsSeparator) is { } unsendable
            ? throw new ArgumentException(
                $"The ID '{unsendable}' contains a comma, and this request separates its IDs by commas. Read that item by its ID instead.", nameof(ids))
            : string.Join(Separator, ids);

    public static bool HoldsSeparator(string id) => id.Contains(Separator, StringComparison.Ordinal);
}
