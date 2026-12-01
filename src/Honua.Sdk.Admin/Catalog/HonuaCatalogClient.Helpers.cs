// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private static bool TryReadSourceDescriptor(JsonElement spec, out SourceDescriptor descriptor)
    {
        foreach (var candidate in EnumerateDescriptorCandidates(spec))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize(candidate.GetRawText(), HonuaAdminJsonContext.Default.SourceDescriptor);
                if (parsed is not null)
                {
                    descriptor = parsed;
                    return true;
                }
            }
            catch (JsonException)
            {
                // Try the next known descriptor shape.
            }
        }

        descriptor = default!;
        return false;
    }

    private static IEnumerable<JsonElement> EnumerateDescriptorCandidates(JsonElement spec)
    {
        if (spec.ValueKind != JsonValueKind.Object)
        {
            yield break;
        }

        if (spec.TryGetProperty("sourceDescriptor", out var sourceDescriptor) &&
            sourceDescriptor.ValueKind == JsonValueKind.Object)
        {
            yield return sourceDescriptor;
        }

        if (spec.TryGetProperty("descriptor", out var descriptor) &&
            descriptor.ValueKind == JsonValueKind.Object)
        {
            yield return descriptor;
        }

        yield return spec;
    }

    private static string? GetSpecString(JsonElement? spec, params string[] names)
    {
        if (spec is null || spec.Value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var name in names)
        {
            if (spec.Value.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static int? GetSpecInt(JsonElement? spec, params string[] names)
    {
        if (spec is null || spec.Value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var name in names)
        {
            if (spec.Value.TryGetProperty(name, out var value) && value.TryGetInt32(out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static string GetResourceId(MetadataResource resource)
        => FirstNonWhiteSpace(resource.Metadata?.Id, resource.Metadata?.Name, GetSpecString(resource.Spec, "id", "name")) ??
           string.Empty;

    private static string GetResourceName(MetadataResource resource)
        => FirstNonWhiteSpace(resource.Metadata?.Name, GetSpecString(resource.Spec, "name", "title"), resource.Metadata?.Id) ??
           string.Empty;

    private static string? GetOwner(MetadataResource? resource)
        => FirstNonWhiteSpace(
            GetDictionaryValue(resource?.Metadata?.Labels, "owner"),
            GetDictionaryValue(resource?.Metadata?.Labels, "honua.io/owner"),
            GetDictionaryValue(resource?.Metadata?.Annotations, "owner"),
            GetDictionaryValue(resource?.Metadata?.Annotations, "honua.io/owner"));

    private static ReadOnlyCollection<string> GetTags(MetadataResource? resource)
    {
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddSplitValues(tags, GetDictionaryValue(resource?.Metadata?.Labels, "tags"));
        AddSplitValues(tags, GetDictionaryValue(resource?.Metadata?.Labels, "honua.io/tags"));
        AddSplitValues(tags, GetDictionaryValue(resource?.Metadata?.Annotations, "tags"));
        AddSplitValues(tags, GetDictionaryValue(resource?.Metadata?.Annotations, "honua.io/tags"));

        if (resource?.Metadata?.Labels is not null)
        {
            foreach (var (key, value) in resource.Metadata.Labels)
            {
                if (key.StartsWith("tag/", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("tags/", StringComparison.OrdinalIgnoreCase))
                {
                    AddSplitValues(tags, value);
                }
            }
        }

        return tags.OrderBy(static tag => tag, StringComparer.OrdinalIgnoreCase).ToList().AsReadOnly();
    }

    private static void AddSplitValues(HashSet<string> values, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        foreach (var value in raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            values.Add(value);
        }
    }

    private static string? GetDictionaryValue(Dictionary<string, string>? values, string key)
        => values is not null && values.TryGetValue(key, out var value) ? value : null;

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
            Crs = ToSpatialReference(extent.SpatialReference)
        };
    }

    private static string? ToSpatialReference(CatalogFeatureServerSpatialReference? spatialReference)
    {
        if (spatialReference is null)
        {
            return null;
        }

        return spatialReference.LatestWkid > 0
            ? $"EPSG:{spatialReference.LatestWkid.ToString(CultureInfo.InvariantCulture)}"
            : spatialReference.Wkid > 0
                ? $"EPSG:{spatialReference.Wkid.ToString(CultureInfo.InvariantCulture)}"
                : spatialReference.Wkt;
    }

    private static string? NormalizeGeometryType(string? geometryType)
    {
        if (string.IsNullOrWhiteSpace(geometryType))
        {
            return null;
        }

        return geometryType.Trim() switch
        {
            "esriGeometryPoint" => "Point",
            "esriGeometryMultipoint" => "MultiPoint",
            "esriGeometryPolyline" => "Polyline",
            "esriGeometryPolygon" => "Polygon",
            "esriGeometryEnvelope" => "Envelope",
            var value => value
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

    private static string BuildQuery(params ReadOnlySpan<(string Key, string? Value)> parameters)
        => AdminQueryString.Format(parameters);

    private static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);
}
