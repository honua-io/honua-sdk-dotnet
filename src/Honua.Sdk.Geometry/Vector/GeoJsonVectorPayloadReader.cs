// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>
/// Reads GeoJSON feature payloads into typed vector features.
/// </summary>
public sealed class GeoJsonVectorPayloadReader : IVectorPayloadReader
{
    /// <summary>Shared stateless reader instance.</summary>
    public static GeoJsonVectorPayloadReader Instance { get; } = new();

    /// <inheritdoc />
    public VectorPayloadFormat Format => VectorPayloadFormat.GeoJson;

    /// <inheritdoc />
    public async Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        return Read(document.RootElement, options);
    }

    /// <summary>
    /// Reads a GeoJSON payload from a JSON element.
    /// </summary>
    public VectorPayloadFeatureSet Read(JsonElement root, VectorPayloadReadOptions? options = null)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("GeoJSON vector payload must be a JSON object.");
        }

        var type = TryGetString(root, "type");
        var frame = ResolveCoordinateFrame(root, options);

        if (string.Equals(type, "Feature", StringComparison.OrdinalIgnoreCase))
        {
            var feature = ReadFeature(root, frame);
            return new VectorPayloadFeatureSet
            {
                Format = Format,
                Features = [feature],
                NumberReturned = 1,
                Crs = frame.Crs
            }.ApplyQuery(options?.Query);
        }

        if (!string.Equals(type, "FeatureCollection", StringComparison.OrdinalIgnoreCase))
        {
            throw new JsonException("GeoJSON vector payload must be a Feature or FeatureCollection.");
        }

        var features = root.TryGetProperty("features", out var featuresElement) &&
            featuresElement.ValueKind == JsonValueKind.Array
                ? featuresElement.EnumerateArray()
                    .Where(featureElement => featureElement.ValueKind == JsonValueKind.Object)
                    .Select(featureElement => ReadFeature(featureElement, frame))
                    .ToList()
                : [];
        var links = ReadLinks(root).ToList();

        return new VectorPayloadFeatureSet
        {
            Format = Format,
            Features = features,
            NumberMatched = TryGetInt64(root, "numberMatched"),
            NumberReturned = TryGetInt32(root, "numberReturned") ?? features.Count,
            HasMoreResults = links.Any(link => string.Equals(link.Rel, "next", StringComparison.OrdinalIgnoreCase)),
            Extent = ReadBbox(root, frame),
            Crs = frame.Crs,
            Links = links
        }.ApplyQuery(options?.Query);
    }

    private static VectorPayloadFeature ReadFeature(JsonElement featureElement, CoordinateFrame frame)
    {
        var geometryJson = featureElement.TryGetProperty("geometry", out var geometryElement) &&
            geometryElement.ValueKind is JsonValueKind.Object
                ? geometryElement.Clone()
                : (JsonElement?)null;
        var geometry = geometryJson.HasValue
            ? GeoJsonGeometryConverter.ReadGeometry(geometryJson.Value, frame.Factory)
            : null;
        if (geometry is not null && frame.IsNorthFirst)
        {
            geometry.Apply(SwapXyCoordinateFilter.Instance);
            geometryJson = GeoJsonGeometryConverter.WriteGeometry(geometry);
        }

        return new VectorPayloadFeature
        {
            Id = featureElement.TryGetProperty("id", out var idElement) ? JsonElementToString(idElement) : null,
            Attributes = featureElement.TryGetProperty("properties", out var propertiesElement)
                ? ReadProperties(propertiesElement)
                : new Dictionary<string, JsonElement>(),
            Geometry = geometry,
            GeometryJson = geometryJson
        };
    }

    private static Dictionary<string, JsonElement> ReadProperties(JsonElement propertiesElement)
    {
        if (propertiesElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in propertiesElement.EnumerateObject())
        {
            properties[property.Name] = property.Value.Clone();
        }

        return properties;
    }

    private static IEnumerable<VectorPayloadLink> ReadLinks(JsonElement root)
    {
        if (!root.TryGetProperty("links", out var linksElement) ||
            linksElement.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var linkElement in linksElement.EnumerateArray())
        {
            if (linkElement.ValueKind != JsonValueKind.Object ||
                !linkElement.TryGetProperty("href", out var hrefElement) ||
                hrefElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(hrefElement.GetString()))
            {
                continue;
            }

            yield return new VectorPayloadLink
            {
                Href = hrefElement.GetString()!,
                Rel = TryGetString(linkElement, "rel"),
                Type = TryGetString(linkElement, "type"),
                Title = TryGetString(linkElement, "title")
            };
        }
    }

    private static Envelope? ReadBbox(JsonElement root, CoordinateFrame frame)
    {
        if (!root.TryGetProperty("bbox", out var bboxElement) ||
            bboxElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var coordinates = bboxElement.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Number)
            .Select(item => item.GetDouble())
            .ToArray();

        // RFC 7946 section 5: a 2D bbox is [west, south, east, north] (4 elements);
        // a 3D bbox is [west, south, minElev, east, north, maxElev] (6 elements).
        // For 3D, the horizontal coordinates live at indices 0,1,3,4 and the
        // elevation values at indices 2,5 are ignored. Other lengths are rejected.
        if (coordinates.Length is not (4 or 6))
        {
            return null;
        }

        var reference = frame.Crs is null
            ? HonuaSpatialReference.FromWkid(4326)
            : HonuaSpatialReference.TryParse(frame.Crs, out var crs) ? crs : null;
        return ExtentCorners.ToEnvelope(ReadCorner(0), ReadCorner(coordinates.Length / 2), reference);

        Coordinate ReadCorner(int index) => frame.IsNorthFirst
            ? new Coordinate(coordinates[index + 1], coordinates[index])
            : new Coordinate(coordinates[index], coordinates[index + 1]);
    }

    private static CoordinateFrame ResolveCoordinateFrame(JsonElement root, VectorPayloadReadOptions? options)
    {
        var crsText = string.IsNullOrWhiteSpace(options?.CoordinateCrs) ? null : options.CoordinateCrs;
        var coordinateCrs = crsText is null ? null : CrsName.Parse(crsText);
        var frame = ReadDeclaredFrame(root, options?.GeometryFactory)
            ?? new CoordinateFrame(
                crsText, WithSrid(options?.GeometryFactory, coordinateCrs?.Reference.EpsgOrEsriCode));

        // Many GeoJSON files name EPSG:4326 as a URN in their crs member but still put longitude first,
        // so only the CRS that the server reports for the coordinates changes the order.
        return frame with { IsNorthFirst = coordinateCrs?.IsNorthFirst == true };
    }

    private static CoordinateFrame? ReadDeclaredFrame(JsonElement root, GeometryFactory? factory)
    {
        var name = ReadCrs(root);
        if (root.TryGetProperty("honua:spatialReference", out var reference) &&
            reference.ValueKind == JsonValueKind.Object)
        {
            var isArtifact = TryGetString(reference, "schemaVersion") == "honua.feature-crs/v1";
            var spatialReference = isArtifact ? ReadArtifactReference(reference)
                : name is null ? GeoServicesSpatialReference.Read(reference)
                : null;
            if (isArtifact || spatialReference is not null)
            {
                return new CoordinateFrame(
                    spatialReference?.CrsText, WithSrid(factory, spatialReference?.EpsgOrEsriCode ?? 0));
            }
        }

        return name is null
            ? null
            : new CoordinateFrame(name, WithSrid(factory, HonuaSpatialReference.Parse(name).EpsgOrEsriCode));
    }

    private static GeometryFactory? WithSrid(GeometryFactory? factory, int? srid)
        => srid is not { } value
            ? factory
            : factory?.WithSRID(value) ?? NtsGeometryServices.Instance.CreateGeometryFactory(value);

    private static HonuaSpatialReference? ReadArtifactReference(JsonElement reference)
        => TryGetString(reference, "state") == "known" &&
           reference.TryGetProperty("srid", out var value) &&
           value.ValueKind == JsonValueKind.Number &&
           value.TryGetInt32(out var srid) && srid > 0
            ? HonuaSpatialReference.FromWkid(srid)
            : null;

    private static string? ReadCrs(JsonElement root)
    {
        if (!root.TryGetProperty("crs", out var crsElement) ||
            crsElement.ValueKind != JsonValueKind.Object ||
            !crsElement.TryGetProperty("properties", out var propertiesElement) ||
            propertiesElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = TryGetString(propertiesElement, "name");
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private static long? TryGetInt64(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var property))
        {
            return null;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number when property.TryGetInt64(out var value) => value,
            JsonValueKind.String when long.TryParse(property.GetString(), out var value) => value,
            _ => null
        };
    }

    private static int? TryGetInt32(JsonElement element, string name)
        => element.TryGetProperty(name, out var property) && property.TryGetInt32(out var value)
            ? value
            : null;

    private static string? TryGetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static string? JsonElementToString(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    private sealed record CoordinateFrame(string? Crs, GeometryFactory? Factory, bool IsNorthFirst = false);
}
