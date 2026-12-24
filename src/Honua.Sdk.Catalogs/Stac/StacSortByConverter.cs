// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Catalogs.Stac;

// A GET search takes "-datetime,id" and a POST search takes the same fields as an array of objects.
internal sealed class StacSortByConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var sortBy = JsonDocument.ParseValue(ref reader);
        return sortBy.RootElement.ValueKind == JsonValueKind.Array
            ? string.Join(",", sortBy.RootElement.EnumerateArray().Select(ToExpression))
            : sortBy.RootElement.GetString()!;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var expression in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            writer.WriteStartObject();
            writer.WriteString("field", expression.TrimStart('+', '-'));
            writer.WriteString("direction", expression[0] == '-' ? "desc" : "asc");
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static string ToExpression(JsonElement field)
    {
        var isDescending = field.TryGetProperty("direction", out var direction) && direction.GetString() == "desc";
        return (isDescending ? "-" : "") + field.GetProperty("field").GetString();
    }
}
