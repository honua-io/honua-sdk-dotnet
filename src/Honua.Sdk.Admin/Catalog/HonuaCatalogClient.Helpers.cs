// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.ObjectModel;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private static ReadOnlyCollection<string> NormalizeValues(IEnumerable<string>? values)
        => values is null
            ? []
            : values
                .Where(static value => !string.IsNullOrWhiteSpace(value))
                .Select(static value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static value => value, StringComparer.OrdinalIgnoreCase)
                .ToList()
                .AsReadOnly();

    private static ReadOnlyCollection<string> MergeValues(params IEnumerable<string>[] valueSets)
        => NormalizeValues(valueSets.SelectMany(static values => values));

    private static ReadOnlyCollection<string> SplitCsv(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : NormalizeValues(value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string? FirstNonWhiteSpace(params string?[] values)
        => values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value));

    private static bool HasServiceType(IReadOnlyList<string>? serviceTypes, string serviceType)
        => serviceTypes?.Any(type => string.Equals(type, serviceType, StringComparison.OrdinalIgnoreCase)) == true;

    private static FeatureBoundingBox? ToBoundingBox(CatalogFeatureServerExtent? extent)
    {
        if (extent is null)
        {
            return null;
        }

        return new FeatureBoundingBox
        {
            MinX = extent.XMin,
            MinY = extent.YMin,
            MaxX = extent.XMax,
            MaxY = extent.YMax,
            Crs = ToCrsLabel(extent.SpatialReference)
        };
    }

    private static string? ToCrsLabel(CatalogFeatureServerSpatialReference? spatialReference)
        => HonuaSpatialReference.LabelFor(spatialReference?.Wkid, spatialReference?.LatestWkid)
            ?? (string.IsNullOrWhiteSpace(spatialReference?.Wkt) ? null : spatialReference.Wkt);

    private static string? NormalizeGeometryType(string? geometryType)
    {
        if (string.IsNullOrWhiteSpace(geometryType))
        {
            return null;
        }

        return geometryType.Trim().ToUpperInvariant() switch
        {
            "ESRIGEOMETRYPOINT" or "POINT" => "Point",
            "ESRIGEOMETRYMULTIPOINT" or "MULTIPOINT" => "MultiPoint",
            "ESRIGEOMETRYPOLYLINE" or "POLYLINE" or "LINESTRING" or "MULTILINESTRING" => "Polyline",
            "ESRIGEOMETRYPOLYGON" or "POLYGON" or "MULTIPOLYGON" => "Polygon",
            "ESRIGEOMETRYENVELOPE" or "ENVELOPE" => "Envelope",
            "NONE" => null,
            _ => geometryType.Trim()
        };
    }

    private static FeatureSpatialGeometryType ToFeatureGeometryType(string? geometryType)
        => geometryType switch
        {
            "Point" => FeatureSpatialGeometryType.Point,
            "MultiPoint" => FeatureSpatialGeometryType.MultiPoint,
            "Polyline" => FeatureSpatialGeometryType.Polyline,
            "Polygon" => FeatureSpatialGeometryType.Polygon,
            "Envelope" => FeatureSpatialGeometryType.Envelope,
            _ => FeatureSpatialGeometryType.Unspecified
        };

    private static string? LookupNameQuery(string serviceName)
        => serviceName.Length <= AdminCatalogQuery.MaxNameQueryLength ? serviceName : null;
}
