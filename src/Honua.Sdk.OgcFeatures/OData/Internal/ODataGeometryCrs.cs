// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.OgcFeatures.OData.Internal;

// OData geometry is GeoJSON 2008, where each geometry names its own CRS.
internal static class ODataGeometryCrs
{
    public static string? ReadShared(IEnumerable<JsonElement> entities)
        => ReadEach(entities).Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var name] ? name : null;

    public static void EnsureRequested(IEnumerable<JsonElement> entities, string? requestedCrs)
    {
        if (CrsRequestText.Read(requestedCrs) is not { } requested)
        {
            return;
        }

        foreach (var stated in ReadEach(entities))
        {
            if (!HonuaSpatialReference.TryParse(stated, out var returned) || !returned.IsEquivalentTo(requested))
            {
                throw ODataResponseParser.Reader.Invalid(
                    $"The server returned geometry in {stated ?? "a coordinate reference system that it does not name"}, " +
                    $"not in the requested {requested.Identifier}. OData cannot convert geometry. " +
                    "Read without OutputCrs, or read the Layer over another protocol.");
            }
        }
    }

    private static IEnumerable<string?> ReadEach(IEnumerable<JsonElement> entities)
        => entities
            .Where(static entity => entity.ValueKind == JsonValueKind.Object)
            .SelectMany(static entity => entity.EnumerateObject().Select(static property => property.Value))
            .Where(IsGeometry)
            .Select(static geometry => StatedCrs.FromGeoJsonMember(ReadName(geometry)));

    private static bool IsGeometry(JsonElement value)
        => value.ValueKind == JsonValueKind.Object &&
           value.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String &&
           (value.TryGetProperty("coordinates", out _) || value.TryGetProperty("geometries", out _));

    private static string? ReadName(JsonElement geometry)
        => geometry.TryGetProperty("crs", out var crs) && crs.ValueKind == JsonValueKind.Object &&
           crs.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object &&
           properties.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;
}
