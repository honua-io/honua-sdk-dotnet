// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.Converters;

namespace Honua.Sdk.Geometry;

/// <summary>
/// Converts between GeoJSON geometry objects and NetTopologySuite geometries.
/// </summary>
public static class GeoJsonGeometryConverter
{
    private static readonly JsonSerializerOptions DefaultSerializerOptions = CreateDefaultSerializerOptions();
    private static readonly GeoJsonGeometryJsonContext DefaultJsonContext = new(DefaultSerializerOptions);
    private static readonly ConditionalWeakTable<GeometryFactory, GeoJsonGeometryJsonContext> JsonContextsByGeometryFactory = new();

    /// <summary>
    /// Reads a GeoJSON geometry from a JSON element.
    /// </summary>
    public static NetTopologySuite.Geometries.Geometry ReadGeometry(
        JsonElement geoJson,
        GeometryFactory? geometryFactory = null)
    {
        return ReadGeometry(geoJson.GetRawText(), geometryFactory);
    }

    /// <summary>
    /// Reads a GeoJSON geometry from a JSON string.
    /// </summary>
    public static NetTopologySuite.Geometries.Geometry ReadGeometry(
        string geoJson,
        GeometryFactory? geometryFactory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(geoJson);

        var context = GetJsonContext(geometryFactory);
        var geometry = JsonSerializer.Deserialize(geoJson, context.Geometry)
            ?? throw new JsonException("GeoJSON did not contain a geometry object.");
        if (geometry.Coordinates.Any(static c => double.IsInfinity(c.X) || double.IsInfinity(c.Y)))
        {
            throw new JsonException("GeoJSON geometry coordinates must not be infinite.");
        }

        return geometry;
    }

    /// <summary>
    /// Writes a geometry as a GeoJSON JSON element.
    /// </summary>
    public static JsonElement WriteGeometry(NetTopologySuite.Geometries.Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        return JsonSerializer.SerializeToElement(geometry, DefaultJsonContext.Geometry);
    }

    /// <summary>
    /// Writes a geometry as a GeoJSON string.
    /// </summary>
    public static string WriteGeometryString(NetTopologySuite.Geometries.Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        return JsonSerializer.Serialize(geometry, DefaultJsonContext.Geometry);
    }

    private static GeoJsonGeometryJsonContext GetJsonContext(GeometryFactory? geometryFactory)
        => geometryFactory is null
            ? DefaultJsonContext
            : JsonContextsByGeometryFactory.GetValue(geometryFactory, CreateJsonContext);

    // Threads that use a factory for the first time at the same time each create a context, and options belong to one context.
    private static GeoJsonGeometryJsonContext CreateJsonContext(GeometryFactory geometryFactory)
        => new(CreateSerializerOptions(geometryFactory));

    private static JsonSerializerOptions CreateDefaultSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new GeoJsonConverterFactory());
        return options;
    }

    private static JsonSerializerOptions CreateSerializerOptions(GeometryFactory geometryFactory)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new GeoJsonConverterFactory(geometryFactory));
        return options;
    }
}
