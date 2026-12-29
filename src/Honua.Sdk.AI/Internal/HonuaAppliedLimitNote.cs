// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaAppliedLimitNote
{
    private const string MetadataMember = "_meta";

    internal static JsonElement AddTo(JsonElement result, int appliedLimit)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            if (result.ValueKind == JsonValueKind.Object)
            {
                CopyMembers(writer, result, MetadataMember);
            }
            else
            {
                writer.WritePropertyName("result");
                result.WriteTo(writer);
            }

            WriteMetadata(writer, result, appliedLimit);
            writer.WriteEndObject();
        }

        return JsonElement.Parse(stream.ToArray());
    }

    private static void WriteMetadata(Utf8JsonWriter writer, JsonElement result, int appliedLimit)
    {
        const string truncated = "truncated";
        const string limit = "appliedLimit";
        writer.WriteStartObject(MetadataMember);
        if (result.ValueKind == JsonValueKind.Object
            && result.TryGetProperty(MetadataMember, out var existing)
            && existing.ValueKind == JsonValueKind.Object)
        {
            CopyMembers(writer, existing, truncated, limit);
        }

        writer.WriteBoolean(truncated, true);
        writer.WriteNumber(limit, appliedLimit);
        writer.WriteEndObject();
    }

    private static void CopyMembers(Utf8JsonWriter writer, JsonElement source, params ReadOnlySpan<string> except)
    {
        foreach (var member in source.EnumerateObject())
        {
            if (!except.Contains(member.Name))
            {
                member.WriteTo(writer);
            }
        }
    }
}
