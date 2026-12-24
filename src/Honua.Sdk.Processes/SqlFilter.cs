// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Processes;

internal static class SqlFilter
{
    internal static string? And(params string?[] filters)
    {
        var parts = filters
            .Where(filter => !string.IsNullOrWhiteSpace(filter))
            .Select(filter => filter!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        // The server accepts parentheses only in some filters, so they are added only where OR needs them.
        return parts.Length switch
        {
            0 => null,
            1 => parts[0],
            _ => string.Join(" AND ", parts.Select(part => HasOr(part) ? $"({part})" : part))
        };
    }

    private static bool HasOr(string filter)
    {
        var quote = '\0';
        for (var i = 0; i < filter.Length; i++)
        {
            if (quote != '\0')
            {
                quote = filter[i] == quote ? '\0' : quote;
            }
            else if (filter[i] is '\'' or '"')
            {
                quote = filter[i];
            }
            else if (IsOrAt(filter, i))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOrAt(string filter, int index) =>
        string.Compare(filter, index, "OR", 0, 2, StringComparison.OrdinalIgnoreCase) == 0 &&
        (index == 0 || !IsNamePart(filter[index - 1])) &&
        (index + 2 >= filter.Length || !IsNamePart(filter[index + 2]));

    private static bool IsNamePart(char value) => char.IsLetterOrDigit(value) || value is '_' or '.';
}
