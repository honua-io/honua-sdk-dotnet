// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.AI.Internal;

internal static partial class HonuaJsonSanitizer
{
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

            default:
                element.WriteTo(writer);
                break;
        }
    }

    [GeneratedRegex(
        @"token|secret|password|passphrase|credential|apikey|api[-_ ]?key|proxy[-_ ]?authorization|authorization|auth[-_ ]?(?:token|header|secret|key|password|credential)|bearer|cookie|private[-_ ]?key|connection[-_ ]?(?:string|uri)|dsn",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveKeyRegex();
}
