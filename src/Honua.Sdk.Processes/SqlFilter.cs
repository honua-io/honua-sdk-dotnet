// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.RegularExpressions;

namespace Honua.Sdk.Processes;

internal static partial class SqlFilter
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

    private static bool HasOr(string filter) =>
        Tokens().Matches(filter).Any(static token => token.ValueSpan.Equals("OR", StringComparison.OrdinalIgnoreCase));

    // Texts, quoted names, bracketed names, dates, numbers and words, split where the server splits them: "1OR" is a number and a word.
    [GeneratedRegex(
        @"'[^']*'?|""[^""]*""?|\[[^\]]*\]?|#[^#]*#?|\d[\d.]*(?:[eE][+-]?\d+)?|[\p{L}_][\p{L}\p{N}_.$]*",
        RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();
}
