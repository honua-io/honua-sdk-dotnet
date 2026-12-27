// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.RegularExpressions;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Forms;

/// <summary>Adapts published XLSForm expressions to the portable SDK expression evaluator.</summary>
public sealed partial class PublishedXlsFormExpressions
{
    private readonly HashSet<string> _multipleChoiceFields;

    /// <summary>Creates an expression adapter for the specified multiple-choice and form field identifiers.</summary>
    public PublishedXlsFormExpressions(IEnumerable<string> multipleChoiceFields, IEnumerable<string> fieldIds)
    {
        ArgumentNullException.ThrowIfNull(multipleChoiceFields);
        ArgumentNullException.ThrowIfNull(fieldIds);
        _multipleChoiceFields = new HashSet<string>(multipleChoiceFields, StringComparer.OrdinalIgnoreCase);
        FieldIds = fieldIds.ToArray();
    }

    /// <summary>Ordered field identifiers declared by the published form package.</summary>
    public IReadOnlyList<string> FieldIds { get; }

    [GeneratedRegex("""'(?:(?:'')|[^'])*'|"[^"]*"|(?<field>\$\{(?<id>[A-Za-z_][A-Za-z0-9_-]*)\})|(?<number>[0-9]+(?:\.[0-9]*)?|\.[0-9]+)|(?<name>[A-Za-z_][A-Za-z0-9_-]*)|(?<self>\.)""", RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();

    [GeneratedRegex("""'(?:(?:'')|[^'])*'|(?<selected>\bselected\s*\(\s*(?<value>\$\{[^}]+\}|\.)\s*,\s*(?<code>'(?:''|[^'])*')\s*\))|(?<boolean>\b(?:true|false)\b)(?:\s*\(\s*\))?""", RegexOptions.CultureInvariant)]
    private static partial Regex Calls();

    /// <summary>Compiles an XLSForm expression into the portable SDK expression syntax.</summary>
    public string? Compile(string? expression, string fieldId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldId);
        if (expression is null)
        {
            return null;
        }

        var normalized = Tokens().Replace(expression, token => NormalizeToken(token, fieldId));

        return Calls().Replace(normalized, token => token.Groups["selected"].Success
            ? $"contains(concat(' ', {token.Groups["value"].Value}, ' '), concat(' ', {token.Groups["code"].Value}, ' '))"
            : token.Groups["boolean"].Success ? token.Groups["boolean"].Value : token.Value);
    }

    /// <summary>Creates an evaluation scope record inheriting values from an optional parent record.</summary>
    public static FieldRecord CreateScope(FieldRecord record, FieldRecord? parent = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new FieldRecord
        {
            RecordId = record.RecordId,
            FormId = record.FormId,
            Values = parent is null
                ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, object?>(parent.Values, StringComparer.OrdinalIgnoreCase),
            Media = record.Media,
        };
    }

    /// <summary>Records an answer and its space-delimited multiple-choice alias into an evaluation value map.</summary>
    public void SetAnswer(IDictionary<string, object?> values, string fieldId, object? value)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldId);

        if (value is null or "" or JsonElement { ValueKind: JsonValueKind.Null })
        {
            ClearAnswer(values, fieldId);
            return;
        }

        if (_multipleChoiceFields.Contains(fieldId))
        {
            var codes = value switch
            {
                IEnumerable<string> selected => string.Join(' ', selected),
                JsonElement { ValueKind: JsonValueKind.Array } json =>
                    string.Join(' ', json.EnumerateArray()
                        .Select(static item => item.ValueKind switch
                        {
                            JsonValueKind.String => item.GetString(),
                            JsonValueKind.Null or JsonValueKind.Undefined => null,
                            _ => item.GetRawText(),
                        })
                        .Where(static text => !string.IsNullOrEmpty(text))),
                _ => null,
            };
            if (string.IsNullOrEmpty(codes))
            {
                ClearAnswer(values, fieldId);
                return;
            }

            values[Alias(fieldId)] = codes;
        }

        values[fieldId] = value;
    }

    private void ClearAnswer(IDictionary<string, object?> values, string fieldId)
    {
        values.Remove(fieldId);
        if (_multipleChoiceFields.Contains(fieldId))
        {
            values.Remove(Alias(fieldId));
        }
    }

    private string NormalizeToken(Match token, string fieldId)
    {
        if (token.Groups["field"].Success && _multipleChoiceFields.Contains(token.Groups["id"].Value))
        {
            return Reference(token.Groups["id"].Value);
        }

        if (token.Groups["self"].Success && _multipleChoiceFields.Contains(fieldId))
        {
            return Reference(fieldId);
        }

        return token.Value switch
        {
            "div" => "/",
            "mod" => "%",
            _ when token.Value[0] == '"' => "'" + token.Value[1..^1].Replace("'", "''", StringComparison.Ordinal) + "'",
            _ => token.Value,
        };
    }

    private static string Alias(string fieldId) => $"xlsform:{fieldId}";

    private static string Reference(string fieldId) => "${" + Alias(fieldId) + "}";
}
