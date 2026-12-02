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
        var inQuotes = false;
        var sawAnyChar = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                inQuotes = ReadQuotedChar(text, ref i, ch, field);
                continue;
            }

            switch (ch)
            {
                case '"':
                    inQuotes = true;
                    sawAnyChar = true;
                    break;
                case ',':
                    row.Add(field.ToString());
                    field.Clear();
                    sawAnyChar = true;
                    break;
                case '\r':
                    break;
                case '\n':
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = [];
                    sawAnyChar = false;
                    break;
                default:
                    field.Append(ch);
                    sawAnyChar = true;
                    break;
            }
        }

        if (sawAnyChar || field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    private static bool ReadQuotedChar(string text, ref int index, char ch, StringBuilder field)
    {
        if (ch != '"')
        {
            field.Append(ch);
            return true;
        }

        if (index + 1 < text.Length && text[index + 1] == '"')
        {
            field.Append('"');
            index++;
            return true;
        }

        return false;
    }
}
