// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Reads GeoServices JSON feature payloads into typed vector features.</summary>
public sealed class GeoServicesJsonVectorPayloadReader : IVectorPayloadReader
{
    private static readonly GeometryFactory DefaultGeometryFactory =
        NtsGeometryServices.Instance.CreateGeometryFactory();

    /// <summary>Shared stateless reader instance.</summary>
    public static GeoServicesJsonVectorPayloadReader Instance { get; } = new();

    /// <summary>The GeoServices JSON vector payload format.</summary>
    public VectorPayloadFormat Format => VectorPayloadFormat.GeoServicesJson;

    /// <summary>Reads a GeoServices JSON payload from a stream.</summary>
    public async Task<VectorPayloadFeatureSet> ReadAsync(
        Stream stream,
        VectorPayloadReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        return Read(document.RootElement, options);
    }

    /// <summary>Reads a GeoServices JSON payload from a JSON element.</summary>
    public VectorPayloadFeatureSet Read(JsonElement root, VectorPayloadReadOptions? options = null)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("GeoServices JSON vector payload must be a JSON object.");
        }

        var spatialReference = root.TryGetProperty("spatialReference", out var srElement)
            ? ReadSpatialReferenceIdentifier(srElement)
            : null;
        var rootFactory = CreateGeometryFactory(spatialReference, options?.GeometryFactory);
        var objectIdFieldName = TryGetString(root, "objectIdFieldName");
        var features = ReadFeatures(root, objectIdFieldName, rootFactory).ToList();

        return new VectorPayloadFeatureSet
        {
            Format = Format,
            Features = features,
            NumberMatched = TryGetInt64(root, "count"),
            NumberReturned = features.Count,
            HasMoreResults = TryGetBoolean(root, "exceededTransferLimit"),
            ObjectIdFieldName = objectIdFieldName,
            ObjectIds = ReadObjectIds(root),
            Extent = ReadExtent(root, rootFactory),
            Crs = spatialReference
        };
    }

    private static IEnumerable<VectorPayloadFeature> ReadFeatures(
        JsonElement root,
        string? objectIdFieldName,
        GeometryFactory rootFactory)
    {
        if (!root.TryGetProperty("features", out var featuresElement) ||
            featuresElement.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var featureElement in featuresElement.EnumerateArray())
        {
            if (featureElement.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var attributes = featureElement.TryGetProperty("attributes", out var attributesElement)
                ? ReadAttributes(attributesElement)
                : new Dictionary<string, JsonElement>();
            var id = TryResolveId(attributes, objectIdFieldName);
            var geometryJson = featureElement.TryGetProperty("geometry", out var geometryElement) &&
                geometryElement.ValueKind is JsonValueKind.Object
                    ? geometryElement.Clone()
                    : (JsonElement?)null;
            var geometry = geometryJson.HasValue
                ? ReadGeometry(geometryJson.Value, rootFactory)
                : null;

            yield return new VectorPayloadFeature
            {
                Id = id,
                Attributes = attributes,
                Geometry = geometry,
                GeometryJson = geometryJson,
                Crs = geometry?.SRID > 0
                    ? FormatWkidAuthority(geometry.SRID)
                    : null
            };
        }
    }

    private static Dictionary<string, JsonElement> ReadAttributes(JsonElement attributesElement)
    {
        if (attributesElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in attributesElement.EnumerateObject())
        {
            attributes[property.Name] = property.Value.Clone();
        }

        return attributes;
    }

    private static NetTopologySuite.Geometries.Geometry ReadGeometry(
        JsonElement geometryElement,
        GeometryFactory rootFactory)
    {
        return geometryElement.TryGetProperty("spatialReference", out var geometrySpatialReference) &&
            geometrySpatialReference.ValueKind == JsonValueKind.Object
                ? GeoServicesGeometryConverter.ReadGeometry(geometryElement)
                : GeoServicesGeometryConverter.ReadGeometry(geometryElement, rootFactory);
    }

    private static string? TryResolveId(
        Dictionary<string, JsonElement> attributes,
        string? objectIdFieldName)
    {
        if (!string.IsNullOrWhiteSpace(objectIdFieldName) &&
            attributes.TryGetValue(objectIdFieldName, out var idElement))
        {
            return JsonElementToString(idElement);
        }

        foreach (var candidate in new[] { "OBJECTID", "ObjectID", "objectid", "FID", "id" })
        {
            if (attributes.TryGetValue(candidate, out var candidateIdElement))
            {
                return JsonElementToString(candidateIdElement);
            }
        }

        return null;
    }

    private static List<long> ReadObjectIds(JsonElement root)
    {
        if (!root.TryGetProperty("objectIds", out var objectIdsElement) ||
            objectIdsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var objectIds = new List<long>();
        foreach (var objectIdElement in objectIdsElement.EnumerateArray())
        {
            if (objectIdElement.TryGetInt64(out var objectId))
            {
                objectIds.Add(objectId);
            }
        }

        return objectIds;
    }

    private static Envelope? ReadExtent(JsonElement root, GeometryFactory rootFactory)
    {
        if (!root.TryGetProperty("extent", out var extentElement) ||
            extentElement.ValueKind != JsonValueKind.Object ||
            !TryGetDouble(extentElement, "xmin", out var minX) ||
            !TryGetDouble(extentElement, "ymin", out var minY) ||
            !TryGetDouble(extentElement, "xmax", out var maxX) ||
            !TryGetDouble(extentElement, "ymax", out var maxY))
        {
            return null;
        }

        var envelope = new Envelope(minX, maxX, minY, maxY);
        return rootFactory.SRID > 0
            ? envelope.Copy()
            : envelope;
    }

    private static GeometryFactory CreateGeometryFactory(string? spatialReference, GeometryFactory? fallback)
    {
        if (TryReadSrid(spatialReference, out var srid))
        {
            return (fallback ?? DefaultGeometryFactory).WithSRID(srid);
        }

        return fallback ?? DefaultGeometryFactory;
    }

    internal static string? ReadSpatialReferenceIdentifier(JsonElement spatialReference)
    {
        if (spatialReference.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        // latestWkid carries the EPSG code when wkid is a non-EPSG identifier.
        if (TryReadWkid(spatialReference, "latestWkid", out var latestWkid) && latestWkid > 0)
        {
            return FormatWkidAuthority(latestWkid);
        }

        if (TryReadWkid(spatialReference, "wkid", out var wkid) && wkid > 0)
        {
            return FormatWkidAuthority(wkid);
        }

        return TryGetString(spatialReference, "wkt");
    }

    private static bool TryReadWkid(JsonElement reference, string name, out int wkid)
    {
        wkid = 0;
        if (!reference.TryGetProperty(name, out var value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt32(out wkid),
            JsonValueKind.String => int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out wkid),
            _ => false
        };
    }

    // ESRI:<code> is the PROJ/GDAL/OGC authority name for these codes; keep it for interop.
    internal static string FormatWkidAuthority(int wkid)
    {
        switch (wkid)
        {
            case 102100:
            case 102113:
                return "EPSG:3857";
        }

        return IsNonEpsgWkid(wkid)
            ? string.Create(CultureInfo.InvariantCulture, $"ESRI:{wkid}")
            : string.Create(CultureInfo.InvariantCulture, $"EPSG:{wkid}");
    }

    private static bool IsNonEpsgWkid(int wkid)
        => wkid is (>= 53000 and <= 54999) or (>= 102000 and <= 103999);

    internal static bool TryReadSrid(string? spatialReference, out int srid)
    {
        srid = 0;
        if (string.IsNullOrWhiteSpace(spatialReference))
        {
            return false;
        }

        var trimmed = spatialReference.Trim();
        var separator = trimmed.AsSpan().LastIndexOf(':');
        var code = separator >= 0 ? trimmed[(separator + 1)..] : trimmed;
        return int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out srid) && srid > 0;
    }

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

    private static string? TryGetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static bool TryGetBoolean(JsonElement element, string name)
        => element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.True;

    private static long? TryGetInt64(JsonElement element, string name)
        => element.TryGetProperty(name, out var property) && property.TryGetInt64(out var value)
            ? value
            : null;

    private static bool TryGetInt32(JsonElement element, string name, out int value)
    {
        if (element.TryGetProperty(name, out var property) && property.TryGetInt32(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryGetDouble(JsonElement element, string name, out double value)
    {
        if (element.TryGetProperty(name, out var property) && property.TryGetDouble(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}
