// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Records;

namespace Honua.Sdk.Field.Migration;

internal static class GeoJsonGeometryReader
{
    private const int MinimumPositionsOfARing = 4;

    // Returns the reason when the geometry cannot be imported.
    public static string? TryRead(JsonElement feature, FieldRecord record)
    {
        if (!feature.TryGetProperty("geometry", out var geometry) || geometry.ValueKind == JsonValueKind.Null || HasNoPositions(geometry))
        {
            return null;
        }

        if (!IsGeometry(geometry))
        {
            var type = geometry.ValueKind == JsonValueKind.Object ? geometry.Text("type") : null;
            return $"unreadable {type ?? "untyped"} geometry";
        }

        if (geometry.Text("type") == "Point")
        {
            var position = geometry.GetProperty("coordinates");
            record.Location = new FieldGeoPoint(position[1].GetDouble(), position[0].GetDouble());
            if (position.GetArrayLength() >= 3)
            {
                record.Geometry = geometry.Clone();
            }

            return null;
        }

        record.Geometry = geometry.Clone();
        return null;
    }

    private static bool HasNoPositions(JsonElement geometry)
        => geometry.ValueKind == JsonValueKind.Object
            && geometry.Text("type") is "Point" or "MultiPoint" or "LineString" or "MultiLineString" or "Polygon" or "MultiPolygon"
            && geometry.TryGetProperty("coordinates", out var coordinates)
            && coordinates.ValueKind == JsonValueKind.Array
            && coordinates.GetArrayLength() == 0;

    private static bool IsGeometry(JsonElement geometry)
    {
        if (geometry.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (geometry.Text("type") == "GeometryCollection")
        {
            return geometry.TryGetProperty("geometries", out var parts) && IsArrayOf(parts, IsGeometry);
        }

        return geometry.TryGetProperty("coordinates", out var coordinates) && geometry.Text("type") switch
        {
            "Point" => IsPosition(coordinates),
            "MultiPoint" => IsArrayOf(coordinates, IsPosition),
            "LineString" => IsLine(coordinates),
            "MultiLineString" => IsArrayOf(coordinates, IsLine),
            "Polygon" => IsPolygon(coordinates),
            "MultiPolygon" => IsArrayOf(coordinates, IsPolygon),
            _ => false,
        };
    }

    private static bool IsPolygon(JsonElement value) => IsArrayOf(value, IsRing);

    private static bool IsRing(JsonElement value)
        => IsArrayOf(value, IsPosition)
            && value.GetArrayLength() >= MinimumPositionsOfARing
            && value[0][0].GetDouble().Equals(value[value.GetArrayLength() - 1][0].GetDouble())
            && value[0][1].GetDouble().Equals(value[value.GetArrayLength() - 1][1].GetDouble());

    private static bool IsLine(JsonElement value) => IsArrayOf(value, IsPosition) && value.GetArrayLength() >= 2;

    private static bool IsPosition(JsonElement value)
        => IsArrayOf(value, item => item.ValueKind == JsonValueKind.Number && double.IsFinite(item.GetDouble()))
            && value.GetArrayLength() >= 2;

    private static bool IsArrayOf(JsonElement value, Func<JsonElement, bool> isItem)
        => value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0 && value.EnumerateArray().All(isItem);
}
