// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Field.Migration;

internal static class Slug
{
    public static string From(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "imported_form";
        }

        var builder = new StringBuilder(name.Length);
        var lastWasSeparator = false;
        foreach (var ch in name.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(char.ToLowerInvariant(ch));
                lastWasSeparator = false;
            }
            else if (!lastWasSeparator && builder.Length > 0)
            {
                builder.Append('_');
                lastWasSeparator = true;
            }
        }

        var slug = builder.ToString().Trim('_');
        return slug.Length == 0 ? "imported_form" : slug;
    }
}
