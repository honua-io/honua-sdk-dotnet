// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Scenes;

// The body of a refused session can hold a credential under any name, so only the members that explain the refusal are kept,
// and every value that is left out is also removed from their text.
internal static partial class SceneRefusal
{
    private const string Redacted = "[redacted]";

    // Searching the kept text for every value left out takes time in proportion to the product of their lengths.
    private const int MaxLength = 8 * 1024;

    // A shorter value is no credential, and removing it would only damage the explanation.
    private const int MinCredentialLength = 4;
    private const int MinCredentialPartLength = 8;

    private static readonly FrozenSet<string> ExplainingValues = FrozenSet.Create(
        StringComparer.Ordinal,
        "title", "detail", "message", "description", "status", "code", "machineCode", "kind", "retryable", "retryAfterSeconds",
        "correlationId", "severity", "path", "fieldId", "itemIndex");

    private static readonly FrozenSet<string> ExplainingContainers = FrozenSet.Create(StringComparer.Ordinal, "error", "errors", "details");

    private static readonly JsonWriterOptions ReadableText = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string? ReadExplanation(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        if (body.Length > MaxLength)
        {
            return Redacted;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.EnumerateObject().Any(Explains)
                ? WriteExplanation(document.RootElement)
                : Redacted;
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException)
        {
            return Redacted;
        }
    }

    private static string WriteExplanation(JsonElement refusal)
    {
        var hidden = PatternOf(HiddenValues(refusal));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, ReadableText))
        {
            Write(writer, refusal, text => WordWithCredential().Replace(hidden?.Replace(text, Redacted) ?? text, HideCredential));
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Write(Utf8JsonWriter writer, JsonElement kept, Func<string, string> scrub)
    {
        switch (kept.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var member in kept.EnumerateObject().Where(Explains))
                {
                    writer.WritePropertyName(member.Name);
                    Write(writer, member.Value, scrub);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in kept.EnumerateArray())
                {
                    Write(writer, item, scrub);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(scrub(kept.GetString()!));
                break;
            default:
                kept.WriteTo(writer);
                break;
        }
    }

    private static bool Explains(JsonProperty member) => ExplainingContainers.Contains(member.Name)
        || (ExplainingValues.Contains(member.Name) && member.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array));

    private static IEnumerable<string> HiddenValues(JsonElement kept) => kept.ValueKind switch
    {
        JsonValueKind.Object => kept.EnumerateObject().SelectMany(static member => Explains(member) ? HiddenValues(member.Value) : AllValues(member.Value)),
        JsonValueKind.Array => kept.EnumerateArray().SelectMany(HiddenValues),
        _ => [],
    };

    private static IEnumerable<string> AllValues(JsonElement hidden) => hidden.ValueKind switch
    {
        JsonValueKind.Object => hidden.EnumerateObject().SelectMany(static member => AllValues(member.Value)),
        JsonValueKind.Array => hidden.EnumerateArray().SelectMany(AllValues),
        JsonValueKind.String => [hidden.GetString()!],
        JsonValueKind.Number => [hidden.GetRawText()],
        _ => [],
    };

    // One pass over the text, longest value first: a value that starts with another is removed whole, and no replacement is searched again.
    private static Regex? PatternOf(IEnumerable<string> values)
    {
        var spellings = values
            .SelectMany(Credentials)
            .SelectMany(static value => new[] { value, Uri.EscapeDataString(value) })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static value => value.Length)
            .Select(Regex.Escape)
            .ToArray();
        return spellings.Length == 0 ? null : new Regex(string.Join('|', spellings), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    // The text can repeat a credential without the scheme, the name or the attributes that stand around it in the hidden value.
    private static IEnumerable<string> Credentials(string hiddenValue) => hiddenValue
        .Split([' ', '\t', '\r', '\n', '=', ';', ',', '&', '?', '#', '"', '\''], StringSplitOptions.RemoveEmptyEntries)
        .Where(static part => part.Length >= MinCredentialPartLength)
        .Concat(new[] { hiddenValue.Trim() }.Where(static whole => whole.Length >= MinCredentialLength));

    private static string HideCredential(Match word) =>
        word.Groups["bearer"].Success || word.Value.Contains('=', StringComparison.Ordinal) ? Redacted : word.Value;

    [GeneratedRegex(@"(?<bearer>\S*\bBearer\s+\S+)|\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WordWithCredential();
}
