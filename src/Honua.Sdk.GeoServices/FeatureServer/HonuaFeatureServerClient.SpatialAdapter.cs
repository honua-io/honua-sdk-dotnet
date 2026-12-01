// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    private static FeatureServerSpatialFilter? BuildSpatialFilter(
        FeatureSpatialFilter? spatialFilter,
        FeatureBoundingBox? bbox)
    {
        EnsureSingleSpatialFilter(spatialFilter, bbox);

        if (spatialFilter is not null)
        {
            EnsureSpatialGeometryObject(spatialFilter.Geometry);
            return new FeatureServerSpatialFilter
            {
                Geometry = spatialFilter.Geometry.GetRawText(),
                GeometryType = ToFeatureServerGeometryType(spatialFilter),
                SpatialRel = ToFeatureServerSpatialRelationship(spatialFilter.Relationship)
            };
        }

        if (bbox is null)
        {
            return null;
        }

        var geometry = JsonSerializer.Serialize(
            new FeatureServerEnvelope
            {
                MinX = bbox.MinX,
                MinY = bbox.MinY,
                MaxX = bbox.MaxX,
                MaxY = bbox.MaxY,
            },
            FeatureServerJsonContext.Default.FeatureServerEnvelope);

        return new FeatureServerSpatialFilter
        {
            Geometry = geometry,
            GeometryType = "esriGeometryEnvelope",
            SpatialRel = SpatialRelationship.Intersects
        };
    }

    private static void EnsureSingleSpatialFilter(FeatureSpatialFilter? spatialFilter, FeatureBoundingBox? bbox)
    {
        if (spatialFilter is not null && bbox is not null)
        {
            throw new ArgumentException("Feature query cannot specify both Bbox and SpatialFilter.");
        }
    }

    private static void EnsureSpatialGeometryObject(JsonElement geometry)
    {
        if (geometry.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Feature query spatial filter geometry must be a JSON object.", nameof(geometry));
        }
    }

    private static string ToFeatureServerGeometryType(FeatureSpatialFilter spatialFilter)
    {
        var inferred = InferSpatialGeometryType(spatialFilter.Geometry);
        var geometryType = spatialFilter.GeometryType == FeatureSpatialGeometryType.Unspecified
            ? inferred
            : spatialFilter.GeometryType;

        if (geometryType != inferred)
        {
            throw new ArgumentException(
                "Feature query spatial filter geometry type does not match the geometry object.",
                nameof(spatialFilter));
        }

        return geometryType switch
        {
            FeatureSpatialGeometryType.Point => "esriGeometryPoint",
            FeatureSpatialGeometryType.Envelope => "esriGeometryEnvelope",
            FeatureSpatialGeometryType.MultiPoint => "esriGeometryMultipoint",
            FeatureSpatialGeometryType.Polyline => "esriGeometryPolyline",
            FeatureSpatialGeometryType.Polygon => "esriGeometryPolygon",
            _ => throw new ArgumentOutOfRangeException(
                nameof(spatialFilter),
                spatialFilter.GeometryType,
                "Feature spatial filter geometry type is not supported by FeatureServer shared queries."),
        };
    }

    private static FeatureSpatialGeometryType InferSpatialGeometryType(JsonElement geometry)
    {
        EnsureSpatialGeometryObject(geometry);

        if (geometry.TryGetProperty("x", out _) && geometry.TryGetProperty("y", out _))
            return FeatureSpatialGeometryType.Point;

        if (geometry.TryGetProperty("xmin", out _) &&
            geometry.TryGetProperty("ymin", out _) &&
            geometry.TryGetProperty("xmax", out _) &&
            geometry.TryGetProperty("ymax", out _))
            return FeatureSpatialGeometryType.Envelope;

        if (geometry.TryGetProperty("points", out _))
            return FeatureSpatialGeometryType.MultiPoint;

        if (geometry.TryGetProperty("paths", out _))
            return FeatureSpatialGeometryType.Polyline;

        if (geometry.TryGetProperty("rings", out _))
            return FeatureSpatialGeometryType.Polygon;

        throw new ArgumentException(
            "Feature query spatial filter geometry type could not be inferred from the geometry object.",
            nameof(geometry));
    }

    private static SpatialRelationship ToFeatureServerSpatialRelationship(FeatureSpatialRelationship relationship)
        => relationship switch
        {
            FeatureSpatialRelationship.Unspecified => SpatialRelationship.Intersects,
            FeatureSpatialRelationship.Intersects => SpatialRelationship.Intersects,
            FeatureSpatialRelationship.Within => SpatialRelationship.Within,
            FeatureSpatialRelationship.Contains => SpatialRelationship.Contains,
            FeatureSpatialRelationship.EnvelopeIntersects => SpatialRelationship.EnvelopeIntersects,
            FeatureSpatialRelationship.Crosses => SpatialRelationship.Crosses,
            FeatureSpatialRelationship.Touches => SpatialRelationship.Touches,
            FeatureSpatialRelationship.Overlaps => SpatialRelationship.Overlaps,
            FeatureSpatialRelationship.IndexIntersects => SpatialRelationship.IndexIntersects,
            _ => throw new ArgumentOutOfRangeException(
                nameof(relationship),
                relationship,
                "Feature spatial relationship is not supported by FeatureServer shared queries."),
        };

    private static int? ParseWkid(string? crs)
    {
        if (string.IsNullOrWhiteSpace(crs))
        {
            return null;
        }

        var trimmed = crs.Trim();
        if (IsCrs84(trimmed))
        {
            return 4326;
        }

        if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bareWkid))
        {
            return bareWkid;
        }

        var separatorIndex = Math.Max(trimmed.AsSpan().LastIndexOf(':'), trimmed.AsSpan().LastIndexOf('/'));
        if (separatorIndex < 0)
        {
            return null;
        }

        return int.TryParse(trimmed[(separatorIndex + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var wkid)
            ? wkid
            : null;
    }

    private static bool IsCrs84(string crs) =>
        string.Equals(crs, "CRS84", StringComparison.OrdinalIgnoreCase) ||
        crs.EndsWith("/CRS84", StringComparison.OrdinalIgnoreCase) ||
        crs.EndsWith(":CRS84", StringComparison.OrdinalIgnoreCase);
}
