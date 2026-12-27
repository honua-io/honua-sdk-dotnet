// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;

namespace Honua.Sdk.Field.Migration;

internal static class Csv
{
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text)
    {
        var rows = new List<IReadOnlyList<string>>();
        if (string.IsNullOrEmpty(text))
        {
            return rows;
        }

        var field = new StringBuilder();
        var row = new List<string>();
        var sawAnyChar = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '"')
            {
                sawAnyChar = true;
                i = ReadQuotedSegment(text, i + 1, field);
                continue;
            }

            if (ch == ',')
            {
                row.Add(field.ToString());
                field.Clear();
                sawAnyChar = true;
            }
            else if (ch is '\n' or '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = [];
                sawAnyChar = false;
            }
            else
            {
                field.Append(ch);
                sawAnyChar = true;
            }
        }

        if (sawAnyChar || field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    private static int ReadQuotedSegment(string text, int startIndex, StringBuilder field)
    {
        for (var i = startIndex; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch != '"')
            {
                field.Append(ch);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '"')
            {
                field.Append('"');
                i++;
                continue;
            }

            return i;
        }

        return text.Length - 1;
    }
}
