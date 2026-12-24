// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class GeoParquetMetadataParser
{
    internal static GeoParquetMetadata Parse(string geoJson)
    {
        using var doc = JsonDocument.Parse(geoJson);
        var root = doc.RootElement;
        var version = ReadJsonString(root, "version") ?? "1.0.0";
        var primaryColumn = ReadJsonString(root, "primary_column") ?? "geometry";
        var columns = new Dictionary<string, GeoParquetColumnMetadata>(StringComparer.Ordinal);

        if (root.TryGetProperty("columns", out var colsEl) && colsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in colsEl.EnumerateObject())
            {
                columns[prop.Name] = ParseGeoColumn(prop.Value);
            }
        }

        return new GeoParquetMetadata
        {
            Version = version,
            PrimaryColumn = primaryColumn,
            Columns = columns,
        };
    }

    private static GeoParquetColumnMetadata ParseGeoColumn(JsonElement colEl)
    {
        var geometryTypes = new List<string>();
        if (colEl.TryGetProperty("geometry_types", out var gtEl) && gtEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in gtEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } text)
                {
                    geometryTypes.Add(text);
                }
            }
        }

        Envelope? bbox = null;
        if (colEl.TryGetProperty("bbox", out var bboxEl) && bboxEl.ValueKind == JsonValueKind.Array)
        {
            var values = bboxEl.EnumerateArray()
                .Where(static e => e.ValueKind == JsonValueKind.Number)
                .Select(static e => e.GetDouble())
                .ToArray();
            if (values.Length == 6)
            {
                bbox = ExtentCorners.ToEnvelope(new Coordinate(values[0], values[1]), new Coordinate(values[3], values[4]));
            }
            else if (values.Length >= 4)
            {
                bbox = ExtentCorners.ToEnvelope(new Coordinate(values[0], values[1]), new Coordinate(values[2], values[3]));
            }
        }

        var hasCrsProperty = colEl.TryGetProperty("crs", out var crsEl);
        JsonElement? rawCrs = hasCrsProperty && crsEl.ValueKind != JsonValueKind.Null
            ? crsEl.Clone()
            : null;
        var (crs, srid) = hasCrsProperty
            ? (rawCrs.HasValue ? ResolveProjJsonCrs(rawCrs.Value) : (null, null))
            : ("OGC:CRS84", 4326);

        return new GeoParquetColumnMetadata
        {
            Encoding = ReadJsonString(colEl, "encoding") ?? "WKB",
            GeometryTypes = geometryTypes,
            BoundingBox = bbox,
            Edges = ReadJsonString(colEl, "edges"),
            Orientation = ReadJsonString(colEl, "orientation"),
            Crs = crs,
            Srid = srid,
            RawCrs = rawCrs,
        };
    }

    private static (string? Crs, int? Srid) ResolveProjJsonCrs(JsonElement crsObj)
    {
        if (crsObj.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        if (crsObj.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Object)
        {
            var authority = ReadJsonString(idEl, "authority");
            if (idEl.TryGetProperty("code", out var codeEl) &&
                codeEl.ValueKind is JsonValueKind.Number or JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(codeEl.ToString()))
            {
                return AuthorityCrs.Resolve(authority, codeEl.ToString());
            }
        }

        return (ReadJsonString(crsObj, "name"), null);
    }

    private static string? ReadJsonString(JsonElement element, string name)
        => element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
}
