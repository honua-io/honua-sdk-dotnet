// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Honua.Sdk.Geometry.Vector.Internal;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Reads GeoServices JSON feature payloads into typed vector features.</summary>
public sealed class GeoServicesJsonVectorPayloadReader : IVectorPayloadReader
{
    private static readonly string[] DimensionFlags = ["hasZ", "hasM"];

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

        ThrowIfError(root);

        var spatialReference = root.TryGetProperty("spatialReference", out var srElement)
            ? GeoServicesSpatialReference.Read(srElement)
            : null;
        var fallbackFactory = options?.GeometryFactory ?? DefaultGeometryFactory;
        var rootFactory = spatialReference?.EpsgOrEsriCode is { } srid ? fallbackFactory.WithSRID(srid) : fallbackFactory;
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
            Extent = ReadExtent(root, spatialReference),
            Crs = spatialReference?.CrsText
        }.ApplyQuery(options?.Query);
    }

    private static void ThrowIfError(JsonElement root)
    {
        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object && !root.TryGetProperty("features", out _))
        {
            throw new JsonException($"The GeoServices payload is an error, not features: {error.GetRawText()}");
        }
    }

    // A feature set may state hasZ and hasM once for all its geometries.
    private static JsonElement StateDimensions(JsonElement geometry, JsonElement root)
    {
        string[] stated = [.. DimensionFlags.Where(name => TryGetBoolean(root, name) && !geometry.TryGetProperty(name, out _))];
        if (stated.Length == 0)
        {
            return geometry;
        }

        var complete = JsonObject.Create(geometry)!;
        foreach (var name in stated)
        {
            complete[name] = true;
        }

        return JsonElement.Parse(complete.ToJsonString());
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
                ? ReadGeometry(StateDimensions(geometryJson.Value, root), rootFactory)
                : null;

            yield return new VectorPayloadFeature
            {
                Id = id,
                Attributes = attributes,
                Geometry = geometry,
                GeometryJson = geometryJson,
                Crs = HonuaSpatialReference.LabelFor(geometry?.SRID)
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
            objectIds.Add(objectIdElement.ValueKind == JsonValueKind.Number && objectIdElement.TryGetInt64(out var objectId)
                ? objectId
                : throw new JsonException($"The object id {objectIdElement.GetRawText()} is not an integer."));
        }

        return objectIds;
    }

    private static Envelope? ReadExtent(JsonElement root, HonuaSpatialReference? rootReference)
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

        var reference = extentElement.TryGetProperty("spatialReference", out var ownReference)
            ? GeoServicesSpatialReference.Read(ownReference) ?? rootReference
            : rootReference ?? (root.TryGetProperty("spatialReference", out _) ? null : HonuaSpatialReference.FromWkid(4326));
        return ExtentCorners.ToEnvelope(new Coordinate(minX, minY), new Coordinate(maxX, maxY), reference);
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
        => element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out var value)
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
        if (element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetDouble(out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}
