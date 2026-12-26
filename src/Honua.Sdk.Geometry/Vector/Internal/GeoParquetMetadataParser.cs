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
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("GeoParquet metadata must be a JSON object.");
        }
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

        var hasCrsProperty = colEl.TryGetProperty("crs", out var crsEl);
        JsonElement? rawCrs = hasCrsProperty && crsEl.ValueKind != JsonValueKind.Null
            ? crsEl.Clone()
            : null;
        var (crs, srid) = hasCrsProperty
            ? (rawCrs.HasValue ? ResolveProjJsonCrs(rawCrs.Value) : (null, null))
            : ("OGC:CRS84", 4326);
        var crsReference = srid is > 0 ? HonuaSpatialReference.FromWkid(srid.Value) : null;

        return new GeoParquetColumnMetadata
        {
            Encoding = ReadJsonString(colEl, "encoding") ?? "WKB",
            GeometryTypes = geometryTypes,
            BoundingBox = ReadBoundingBox(colEl, crsReference),
            Edges = ReadJsonString(colEl, "edges"),
            Orientation = ReadJsonString(colEl, "orientation"),
            Crs = crs,
            Srid = srid,
            RawCrs = rawCrs,
        };
    }

    private static Envelope? ReadBoundingBox(JsonElement column, HonuaSpatialReference? crs)
    {
        if (!column.TryGetProperty("bbox", out var bounds) || bounds.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var values = bounds.EnumerateArray()
            .Where(static value => value.ValueKind == JsonValueKind.Number)
            .Select(static value => value.GetDouble())
            .ToArray();
        if (values.Any(static value => !double.IsFinite(value)))
        {
            return null;
        }
        return values.Length switch
        {
            6 => ExtentCorners.ToEnvelope(new Coordinate(values[0], values[1]), new Coordinate(values[3], values[4]), crs),
            >= 4 => ExtentCorners.ToEnvelope(new Coordinate(values[0], values[1]), new Coordinate(values[2], values[3]), crs),
            _ => null,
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
