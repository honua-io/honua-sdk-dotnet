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
                bbox = new Envelope(values[0], values[3], values[1], values[4]);
            }
            else if (values.Length >= 4)
            {
                bbox = new Envelope(values[0], values[2], values[1], values[3]);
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
            if (idEl.TryGetProperty("code", out var codeEl))
            {
                return ResolveAuthorityCode(authority, codeEl);
            }
        }

        return (ReadJsonString(crsObj, "name"), null);
    }

    private static (string? Crs, int? Srid) ResolveAuthorityCode(string? authority, JsonElement codeEl)
    {
        if (codeEl.ValueKind == JsonValueKind.Number && codeEl.TryGetInt32(out var code))
        {
            var label = string.IsNullOrWhiteSpace(authority) ? $"EPSG:{code}" : $"{authority}:{code}";
            var srid = string.IsNullOrWhiteSpace(authority) || string.Equals(authority, "EPSG", StringComparison.OrdinalIgnoreCase)
                ? code
                : (int?)null;
            return (label, srid);
        }

        if (codeEl.ValueKind == JsonValueKind.String && codeEl.GetString() is { } codeText)
        {
            var label = string.IsNullOrWhiteSpace(authority) ? codeText : $"{authority}:{codeText}";
            var srid = string.Equals(authority, "OGC", StringComparison.OrdinalIgnoreCase)
                && string.Equals(codeText, "CRS84", StringComparison.OrdinalIgnoreCase)
                    ? 4326
                    : (int?)null;
            return (label, srid);
        }

        return (null, null);
    }

    private static string? ReadJsonString(JsonElement element, string name)
        => element.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
}
