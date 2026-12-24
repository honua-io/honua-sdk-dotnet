// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Geometry;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

public sealed partial class HonuaOgcFeaturesClient
{
    /// <summary>Gets the OGC API Features landing page document.</summary>
    public async Task<OgcLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath}?f=json", cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcFeaturesJsonContext.Default.OgcLandingPage, "landing page");
    }

    /// <summary>Gets the OGC API Features conformance declaration.</summary>
    public async Task<OgcConformance> GetConformanceAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath}/conformance?f=json", cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcFeaturesJsonContext.Default.OgcConformance, "conformance");
    }

    /// <summary>Lists all collections published by the OGC API Features service.</summary>
    public async Task<IReadOnlyList<OgcCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default)
    {
        var body = await GetStringAsync($"{BasePath}/collections?f=json", cancellationToken).ConfigureAwait(false);
        var response = HonuaResponseReader.Default.Read(body, OgcFeaturesJsonContext.Default.OgcCollectionsResponse, "collections");
        return response.Collections?.AsReadOnly() ?? (IReadOnlyList<OgcCollection>)[];
    }

    /// <summary>Gets metadata for a single OGC API Features collection.</summary>
    public async Task<OgcCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcFeaturesJsonContext.Default.OgcCollection, "collection");
    }

    /// <summary>Gets the JSON Schema queryables definition for a collection.</summary>
    public async Task<OgcQueryables> GetQueryablesAsync(string collectionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        var url = $"{BasePath}/collections/{HonuaPathSegment.Escape(collectionId, nameof(collectionId))}/queryables?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return HonuaResponseReader.Default.Read(body, OgcFeaturesJsonContext.Default.OgcQueryables, "queryables");
    }

    /// <summary>Discovers capabilities and schema for a provider-neutral source descriptor.</summary>
    public async Task<SourceDescriptor> GetDescriptorAsync(SourceDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (string.IsNullOrWhiteSpace(descriptor.Locator.CollectionId))
        {
            throw new ArgumentException(
                "OGC API Features descriptor discovery requires SourceDescriptor.Locator.CollectionId.",
                nameof(descriptor));
        }

        var collection = await GetCollectionAsync(descriptor.Locator.CollectionId, cancellationToken).ConfigureAwait(false);
        var queryables = await TryGetQueryablesAsync(descriptor.Locator.CollectionId, cancellationToken).ConfigureAwait(false);
        var supportsEdits = await DeclaresTransactionsAsync(cancellationToken).ConfigureAwait(false);
        return descriptor with
        {
            Capabilities = BuildDiscoveredCapabilities(supportsEdits),
            Schema = BuildSourceSchema(collection, queryables) with
            {
                EditCapabilities = supportsEdits ? OgcEditCapabilities : UndeclaredEditCapabilities,
            },
        };
    }

    private Task<OgcQueryables?> TryGetQueryablesAsync(string collectionId, CancellationToken cancellationToken)
        => ReadWhenPublishedAsync(GetQueryablesAsync(collectionId, cancellationToken));

    private async Task<bool> DeclaresTransactionsAsync(CancellationToken cancellationToken)
    {
        var conformance = await ReadWhenPublishedAsync(GetConformanceAsync(cancellationToken)).ConfigureAwait(false);
        return conformance?.ConformsTo?.Any(
            conformanceClass => conformanceClass.EndsWith("/conf/create-replace-delete", StringComparison.Ordinal)) is true;
    }

    private static async Task<T?> ReadWhenPublishedAsync<T>(Task<T> read)
        where T : class
    {
        try
        {
            return await read.ConfigureAwait(false);
        }
        catch (HonuaHttpException ex) when (
            ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotImplemented)
        {
            return null;
        }
    }

    private static List<string> BuildDiscoveredCapabilities(bool supportsEdits)
        => FeatureCapabilities.All
            .Where(FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.OgcFeatures).Contains)
            .Where(capability => supportsEdits || capability != FeatureCapabilities.ApplyEdits)
            .ToList();

    private static SourceSchema BuildSourceSchema(OgcCollection collection, OgcQueryables? queryables)
    {
        var fields = BuildQueryableFields(queryables);
        var spatialReference =
            collection.StorageCrs ??
            collection.Extent?.Spatial?.Crs ??
            (collection.Crs is { Count: > 0 } ? collection.Crs[0] : null);
        var primaryKey = fields.FirstOrDefault(
            field => string.Equals(field.Name, "id", StringComparison.OrdinalIgnoreCase))?.Name;

        return new SourceSchema
        {
            Fields = fields,
            PrimaryKey = primaryKey,
            GeometryType = FeatureSpatialGeometryType.Unspecified,
            Extent = ToFeatureBoundingBox(collection.Extent?.Spatial, spatialReference),
            SpatialReference = spatialReference,
            AttachmentCapabilities = OgcAttachmentCapabilities,
        };
    }

    private static List<SourceField> BuildQueryableFields(OgcQueryables? queryables)
    {
        if (queryables?.Properties is not { Count: > 0 } properties)
        {
            return [];
        }

        var required = new HashSet<string>(queryables.Required ?? [], StringComparer.Ordinal);
        return properties.Select(property => ToSourceField(property.Key, property.Value, required)).ToList();
    }

    private static SourceField ToSourceField(string name, JsonElement schema, HashSet<string> required)
        => new()
        {
            Name = name,
            Alias = TryGetStringProperty(schema, "title"),
            Type = GetJsonSchemaType(schema),
            Nullable = GetJsonSchemaNullable(name, schema, required),
            Length = TryGetIntProperty(schema, "maxLength"),
            Required = required.Contains(name),
            DefaultValue = TryGetPropertyClone(schema, "default"),
            Domain = TryGetPropertyClone(schema, "enum"),
        };

    private static string? GetJsonSchemaType(JsonElement schema)
    {
        if (!schema.TryGetProperty("type", out var type))
        {
            return null;
        }

        return type.ValueKind switch
        {
            JsonValueKind.String => type.GetString(),
            JsonValueKind.Array => string.Join(
                "|",
                type.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString())),
            _ => type.GetRawText(),
        };
    }

    private static bool? GetJsonSchemaNullable(string name, JsonElement schema, HashSet<string> required)
    {
        if (schema.TryGetProperty("nullable", out var nullable) &&
            nullable.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return nullable.GetBoolean();
        }

        return !required.Contains(name);
    }

    private static string? TryGetStringProperty(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static int? TryGetIntProperty(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) && property.TryGetInt32(out var value)
            ? value
            : null;

    private static JsonElement? TryGetPropertyClone(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) &&
           property.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null
            ? property.Clone()
            : null;

    private static FeatureBoundingBox? ToFeatureBoundingBox(OgcSpatialExtent? spatialExtent, string? fallbackCrs)
    {
        if (spatialExtent?.Bbox is not { Count: > 0 } bboxes || bboxes[0] is not { Count: 4 or 6 } bbox)
        {
            return null;
        }

        var is3D = bbox.Count == 6;
        var extent = new FeatureBoundingBox
        {
            MinX = bbox[0],
            MinY = bbox[1],
            MaxX = is3D ? bbox[3] : bbox[2],
            MaxY = is3D ? bbox[4] : bbox[3],
            Crs = spatialExtent.Crs,
        }.FromOgcOrder();
        return extent.Crs is null ? extent with { Crs = fallbackCrs } : extent;
    }
}
