// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Honua.Sdk.Scenes;

// The body of a refused session can hold a credential under any name, so only the members that explain the refusal are kept,
// and every credential that is left out is also removed from their text.
internal static class SceneRefusal
{
    // Searching the kept text for every value left out takes time in proportion to the product of their lengths.
    private const int MaxLength = 8 * 1024;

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
            return UnescapedText.Redacted;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.EnumerateObject().Any(Explains)
                ? WriteExplanation(document.RootElement)
                : UnescapedText.Redacted;
        }
        catch (Exception unreadable) when (unreadable is JsonException or InvalidOperationException)
        {
            return UnescapedText.Redacted;
        }
    }

    private static string WriteExplanation(JsonElement refusal)
    {
        var credentials = new SceneCredentialMask(LeftOutValues(refusal));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, ReadableText))
        {
            Write(writer, refusal, credentials.Hide);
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

    private static IEnumerable<NamedValue> LeftOutValues(JsonElement kept) => kept.ValueKind switch
    {
        JsonValueKind.Object => kept.EnumerateObject().SelectMany(static member =>
            Explains(member) ? LeftOutValues(member.Value) : AllValues(member.Value, new NamedValue(member.Name, string.Empty))),
        JsonValueKind.Array => kept.EnumerateArray().SelectMany(LeftOutValues),
        _ => [],
    };

    // A value below a member that holds a credential is a credential, whatever its own name is.
    private static IEnumerable<NamedValue> AllValues(JsonElement leftOut, NamedValue parent) => leftOut.ValueKind switch
    {
        JsonValueKind.Object => leftOut.EnumerateObject().SelectMany(member =>
            AllValues(member.Value, parent.NamesCredential ? parent : new NamedValue(member.Name, string.Empty))),
        JsonValueKind.Array => leftOut.EnumerateArray().SelectMany(item => AllValues(item, parent)),
        JsonValueKind.String => [parent with { Value = leftOut.GetString()! }],
        JsonValueKind.Number => [parent with { Value = leftOut.GetRawText() }],
        _ => [],
    };
}
