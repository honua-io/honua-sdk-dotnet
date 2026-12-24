// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Migration;

internal sealed class ImportedColumns(FormDefinition form)
{
    private static readonly string[] ChosenValueLists = ["choice_values", "other_values"];

    private readonly Dictionary<string, FormField> _fields = form.Sections.SelectMany(section => section.Fields)
        .DistinctBy(field => field.FieldId, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(field => field.FieldId, StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _dropped = [];

    public IEnumerable<string> Dropped => _dropped.Select(column => $"{column} (column not in the form)");

    public bool Holds(string column) => _fields.ContainsKey(column);

    public void Copy(FieldRecord record, string column, JsonElement value)
    {
        if (_fields.TryGetValue(column, out var field))
        {
            record.Values[field.FieldId] = ReadAnswer(field, value);
        }
        else
        {
            Drop(column);
        }
    }

    public void Copy(FieldRecord record, string column, string text)
    {
        if (!_fields.TryGetValue(column, out var field))
        {
            Drop(column);
        }
        else if (text.Length > 0)
        {
            record.Values[field.FieldId] = field.Type == FormFieldType.MultipleChoice ? SplitChoices(field, text) : text;
        }
    }

    private void Drop(string column)
    {
        if (!string.IsNullOrWhiteSpace(column) && !_dropped.Contains(column, StringComparer.OrdinalIgnoreCase))
        {
            _dropped.Add(column);
        }
    }

    private static object? ReadAnswer(FormField field, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && ChosenValues(value) is { } chosen)
        {
            return field.Type != FormFieldType.MultipleChoice && chosen is [var only] ? only : chosen;
        }

        return field.Type == FormFieldType.MultipleChoice && value.ValueKind == JsonValueKind.String
            ? SplitChoices(field, value.GetString()!)
            : JsonValueConverter.ToClrValue(value);
    }

    private static string[]? ChosenValues(JsonElement answer)
    {
        var lists = ChosenValueLists
            .Where(name => answer.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array)
            .Select(name => answer.GetProperty(name))
            .ToList();
        return lists.Count == 0
            ? null
            : [.. lists.SelectMany(list => list.EnumerateArray()).Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)];
    }

    // A choice can hold a comma itself, so the longest text that names a choice wins.
    private static string[] SplitChoices(FormField field, string text)
    {
        var parts = text.Split(',');
        var chosen = new List<string>();
        for (var start = 0; start < parts.Length;)
        {
            var length = parts.Length - start;
            while (length > 1 && !IsChoice(field, Joined(start, length)))
            {
                length--;
            }

            chosen.Add(Joined(start, length));
            start += length;
        }

        return [.. chosen.Where(choice => choice.Length > 0)];

        string Joined(int start, int length) => string.Join(',', parts, start, length).Trim();
    }

    private static bool IsChoice(FormField field, string value)
        => field.Choices.Any(choice => string.Equals(choice.Value, value, StringComparison.Ordinal));
}
