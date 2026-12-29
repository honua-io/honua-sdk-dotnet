// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers;
using System.Text.Json;

namespace Honua.Sdk.Geometry;

internal static class GeoJsonAxisOrder
{
    public static JsonElement WithSwappedAxes(JsonElement geometry)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteGeometry(writer, geometry);
        }

        return JsonElement.Parse(buffer.WrittenSpan);
    }

    private static void WriteGeometry(Utf8JsonWriter writer, JsonElement geometry)
    {
        if (geometry.ValueKind != JsonValueKind.Object)
        {
            geometry.WriteTo(writer);
            return;
        }

        writer.WriteStartObject();
        foreach (var member in geometry.EnumerateObject())
        {
            writer.WritePropertyName(member.Name);
            switch (member.Name, member.Value.ValueKind)
            {
                case ("coordinates", JsonValueKind.Array):
                    WriteCoordinates(writer, member.Value);
                    break;
                case ("bbox", JsonValueKind.Array):
                    WriteBounds(writer, member.Value);
                    break;
                case ("geometries", JsonValueKind.Array):
                    WriteEach(writer, member.Value.EnumerateArray(), WriteGeometry);
                    break;
                default:
                    member.Value.WriteTo(writer);
                    break;
            }
        }

        writer.WriteEndObject();
    }

    private static void WriteCoordinates(Utf8JsonWriter writer, JsonElement coordinates)
    {
        var isPosition = coordinates.GetArrayLength() >= 2 && coordinates[0].ValueKind == JsonValueKind.Number;
        if (isPosition)
        {
            WriteEach(writer, SwapFirstTwo(coordinates.EnumerateArray()), static (target, number) => number.WriteTo(target));
        }
        else if (coordinates.EnumerateArray().All(static part => part.ValueKind == JsonValueKind.Array))
        {
            WriteEach(writer, coordinates.EnumerateArray(), WriteCoordinates);
        }
        else
        {
            coordinates.WriteTo(writer);
        }
    }

    // A box holds its lowest corner and then its highest one.
    private static void WriteBounds(Utf8JsonWriter writer, JsonElement bounds)
    {
        var corners = bounds.EnumerateArray().Chunk(Math.Max(2, bounds.GetArrayLength() / 2));
        WriteEach(writer, corners.SelectMany(SwapFirstTwo), static (target, number) => number.WriteTo(target));
    }

    private static IEnumerable<JsonElement> SwapFirstTwo(IEnumerable<JsonElement> position)
        => position.Take(2).Reverse().Concat(position.Skip(2));

    private static void WriteEach(Utf8JsonWriter writer, IEnumerable<JsonElement> parts, Action<Utf8JsonWriter, JsonElement> write)
    {
        writer.WriteStartArray();
        foreach (var part in parts)
        {
            write(writer, part);
        }

        writer.WriteEndArray();
    }
}
