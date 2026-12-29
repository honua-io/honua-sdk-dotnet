// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaAIFunctionArgumentWriter
{
    internal static Dictionary<string, JsonElement> ToJsonElements(AIFunctionArguments? arguments)
        => ToJsonObject(arguments)
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);

    internal static JsonElement ToJsonObject(AIFunctionArguments? arguments)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteObjectValue(writer, arguments ?? []);
        }

        return JsonElement.Parse(stream.ToArray());
    }

    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case JsonElement el: el.WriteTo(writer); break;
            case string s: writer.WriteStringValue(s); break;
            case bool b: writer.WriteBooleanValue(b); break;
            case int i: writer.WriteNumberValue(i); break;
            case long l: writer.WriteNumberValue(l); break;
            case ulong ul: writer.WriteNumberValue(ul); break;
            case sbyte or byte or short or ushort or uint: writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture)); break;
            case double d: writer.WriteNumberValue(d); break;
            case float f: writer.WriteNumberValue(f); break;
            case decimal m: writer.WriteNumberValue(m); break;
            case IEnumerable<KeyValuePair<string, object?>> map: WriteObjectValue(writer, map); break;
            case System.Collections.IEnumerable seq: WriteSequenceValue(writer, seq); break;
            default: writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    private static void WriteObjectValue(Utf8JsonWriter writer, IEnumerable<KeyValuePair<string, object?>> map)
    {
        writer.WriteStartObject();
        foreach (var (k, v) in map)
        {
            writer.WritePropertyName(k);
            WriteValue(writer, v);
        }

        writer.WriteEndObject();
    }

    private static void WriteSequenceValue(Utf8JsonWriter writer, System.Collections.IEnumerable seq)
    {
        writer.WriteStartArray();
        foreach (var item in seq)
        {
            WriteValue(writer, item);
        }

        writer.WriteEndArray();
    }
}
