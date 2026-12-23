// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.AI.Internal;

internal static partial class HonuaJsonSanitizer
{
    private const string RedactedPlaceholder = "[REDACTED]";

    internal static JsonElement SanitizeElement(JsonElement value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteSanitized(writer, value);
        }

        using var doc = JsonDocument.Parse(stream.ToArray());
        return doc.RootElement.Clone();
    }

    internal static Dictionary<string, JsonElement> SanitizeArguments(Dictionary<string, JsonElement> source)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (key, value) in source)
        {
            if (SensitiveKeyRegex().IsMatch(key))
            {
                continue;
            }

            result[key] = SanitizeElement(value);
        }

        return result;
    }

    [return: NotNullIfNotNull(nameof(value))]
    internal static string? ScrubStringValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var scrubbed = CredentialedUriRegex().Replace(value, "$1" + RedactedPlaceholder + "@");
        scrubbed = QuerySecretRegex().Replace(scrubbed, "$1" + RedactedPlaceholder);
        scrubbed = BearerTokenRegex().Replace(scrubbed, "$1 " + RedactedPlaceholder);
        scrubbed = BasicHeaderTokenRegex().Replace(scrubbed, "$1 " + RedactedPlaceholder);
        scrubbed = BasicCandidateTokenRegex().Replace(scrubbed, static match =>
            LooksLikeBasicCredential(match.Groups[2].ValueSpan)
                ? match.Groups[1].Value + " " + RedactedPlaceholder
                : match.Value);
        return scrubbed;
    }

    private static bool LooksLikeBasicCredential(ReadOnlySpan<char> token)
    {
        var sawLower = false;
        var prevUpper = false;
        foreach (var ch in token)
        {
            if (char.IsAsciiDigit(ch) || ch is '+' or '/' or '=')
            {
                return true;
            }

            var isUpper = char.IsAsciiLetterUpper(ch);
            if (isUpper && (sawLower || prevUpper))
            {
                return true;
            }

            sawLower |= char.IsAsciiLetterLower(ch);
            prevUpper = isUpper;
        }

        return false;
    }

    internal static int MeasureJsonBytes(JsonElement payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            payload.WriteTo(writer);
        }

        return checked((int)stream.Length);
    }

    private static void WriteSanitized(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in element.EnumerateObject())
                {
                    if (SensitiveKeyRegex().IsMatch(prop.Name))
                    {
                        continue;
                    }

                    writer.WritePropertyName(prop.Name);
                    WriteSanitized(writer, prop.Value);
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteSanitized(writer, item);
                }

                writer.WriteEndArray();
                break;

            case JsonValueKind.String:
                writer.WriteStringValue(ScrubStringValue(element.GetString() ?? string.Empty));
                break;

            default:
                element.WriteTo(writer);
                break;
        }
    }

    [GeneratedRegex(
        @"token|secret|password|passphrase|credential|apikey|api[-_ ]?key|proxy[-_ ]?authorization|authorization|auth[-_ ]?(?:token|header|secret|key|password|credential)|bearer|cookie|private[-_ ]?key|connection[-_ ]?(?:string|uri)|dsn",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveKeyRegex();

    [GeneratedRegex(
        @"([?&](?:token|api[_-]?key|apikey|access[_-]?token|refresh[_-]?token|auth[_-]?token|client[_-]?secret|secret|password|passwd|sig|signature|sas|key)=)([^&#\s""']+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuerySecretRegex();

    [GeneratedRegex(
        @"\b(Bearer)\s+([A-Za-z0-9\-._~+/=]{4,})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(
        @"((?:Proxy-)?Authorization\s*[:=]\s*Basic)\s+([A-Za-z0-9+/=]{4,})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BasicHeaderTokenRegex();

    [GeneratedRegex(
        @"\b(Basic)\s+([A-Za-z0-9+/=]{8,})\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex BasicCandidateTokenRegex();

    [GeneratedRegex(
        @"(\b[a-zA-Z][a-zA-Z0-9+.-]*://)([^/@\s""'<>]+)@",
        RegexOptions.CultureInvariant)]
    private static partial Regex CredentialedUriRegex();
}
