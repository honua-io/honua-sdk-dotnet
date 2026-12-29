// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.AI.Internal;

internal static partial class HonuaJsonSanitizer
{
    private const string RedactedPlaceholder = "[REDACTED]";

    private enum SensitiveMember
    {
        Omit,
        Mask,
    }

    internal static JsonElement SanitizeElement(JsonElement value) => Rewrite(value, SensitiveMember.Omit);

    // An approver has to see every argument, so a sensitive one keeps its name and loses only its value.
    internal static Dictionary<string, JsonElement> MaskArguments(Dictionary<string, JsonElement> source)
        => source.ToDictionary(
            static argument => argument.Key,
            static argument => SensitiveKeyRegex().IsMatch(argument.Key)
                ? RedactedValue
                : Rewrite(argument.Value, SensitiveMember.Mask),
            StringComparer.Ordinal);

    private static JsonElement RedactedValue { get; } = JsonElement.Parse($"\"{RedactedPlaceholder}\"");

    private static JsonElement Rewrite(JsonElement value, SensitiveMember sensitiveMember)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteSanitized(writer, value, sensitiveMember);
        }

        using var doc = JsonDocument.Parse(stream.ToArray());
        return doc.RootElement.Clone();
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

    private static void WriteSanitized(Utf8JsonWriter writer, JsonElement element, SensitiveMember sensitiveMember)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in element.EnumerateObject())
                {
                    WriteMember(writer, prop, sensitiveMember);
                }

                writer.WriteEndObject();
                break;

            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteSanitized(writer, item, sensitiveMember);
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

    private static void WriteMember(Utf8JsonWriter writer, JsonProperty member, SensitiveMember sensitiveMember)
    {
        if (!SensitiveKeyRegex().IsMatch(member.Name))
        {
            writer.WritePropertyName(member.Name);
            WriteSanitized(writer, member.Value, sensitiveMember);
        }
        else if (sensitiveMember == SensitiveMember.Mask)
        {
            writer.WriteString(member.Name, RedactedPlaceholder);
        }
    }

    [GeneratedRegex(
        @"token|secret|password|passphrase|credential|apikey|api[-_ ]?key|proxy[-_ ]?authorization|authorization|auth[-_ ]?(?:token|header|secret|key|password|credential)|bearer|cookie|private[-_ ]?key|connection[-_ ]?(?:string|uri)|dsn",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveKeyRegex();

    [GeneratedRegex(
        @"([?&](?:token|api[_-]?key|apikey|access[_-]?token|refresh[_-]?token|auth[_-]?token|client[_-]?secret|secret|password|passwd|sig|signature|sas|key|x-amz-signature|x-amz-security-token|x-amz-credential|x-goog-signature|x-goog-credential)=)([^&#\s""']+)",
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
