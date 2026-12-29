// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

/// <summary>Source kind represented by a <see cref="HonuaLayerReference"/>.</summary>
public enum HonuaLayerReferenceKind
{
    /// <summary>Inline GeoJSON FeatureCollection payload.</summary>
    InlineGeoJson = 0,

    /// <summary>Materialized query-result identifier.</summary>
    QueryResult = 1,

    /// <summary>Catalog layer identifier.</summary>
    CatalogLayer = 2,

    /// <summary>Upstream artifact or feature-stream URI reference.</summary>
    ArtifactRef = 3
}

/// <summary>Optional catalog layer selection filters applied to a <see cref="HonuaLayerReference"/>.</summary>
public sealed record HonuaLayerSelection
{
    /// <summary>Optional SQL WHERE filter expression, combined by AND with every other filter on the layer.</summary>
    public string? Where { get; init; }

    /// <summary>Optional object identifiers to include.</summary>
    public IReadOnlyList<long>? ObjectIds { get; init; }

    /// <summary>Optional bounding box filter as west, south, east and north in EPSG:4326 degrees.</summary>
    public IReadOnlyList<double>? Bbox { get; init; }

    /// <summary>Optional output field names; refused for a process that declares no <c>outFields</c> input.</summary>
    public IReadOnlyList<string>? OutFields { get; init; }
}

/// <summary>Typed reference to a feature layer input for OGC API Processes geoprocessing calls.</summary>
public sealed partial record HonuaLayerReference
{
    private HonuaLayerReference(HonuaLayerReferenceKind kind)
    {
        Kind = kind;
    }

    /// <summary>Source kind of this layer reference.</summary>
    public HonuaLayerReferenceKind Kind { get; }

    /// <summary>Inline GeoJSON FeatureCollection text when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.InlineGeoJson"/>.</summary>
    public string? InlineGeoJson { get; init; }

    /// <summary>Materialized query-result identifier when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.QueryResult"/>.</summary>
    public string? QueryResultId { get; init; }

    /// <summary>Catalog layer identifier when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.CatalogLayer"/>.</summary>
    public int? LayerId { get; init; }

    /// <summary>Artifact, feature-stream, or data URI reference when <see cref="Kind"/> is <see cref="HonuaLayerReferenceKind.ArtifactRef"/>.</summary>
    public string? ArtifactReference { get; init; }

    /// <summary>Wire input key used for artifact references; defaults to <c>input</c>.</summary>
    public string InputKey { get; init; } = "input";

    /// <summary>Optional SQL filter expression for a catalog layer or query result, combined by AND with <see cref="Selection"/>.</summary>
    public string? Where { get; init; }

    /// <summary>Optional selection of a catalog layer. On inline or artifact features only an empty object ID list is accepted; it selects no rows.</summary>
    public HonuaLayerSelection? Selection { get; init; }

    /// <summary>Optional source coordinate reference system; GeoJSON without one is read as EPSG:4326.</summary>
    public HonuaCrsReference? Crs { get; init; }

    /// <summary>Optional requested output coordinate reference system; refused for a process that declares no <c>outSrid</c> input.</summary>
    public HonuaCrsReference? OutputCrs { get; init; }

    /// <summary>Creates a reference to a catalog layer identifier with optional selection and output CRS.</summary>
    public static HonuaLayerReference FromCatalogLayer(
        int layerId,
        HonuaLayerSelection? selection = null,
        HonuaCrsReference? outputCrs = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);
        return new HonuaLayerReference(HonuaLayerReferenceKind.CatalogLayer)
        {
            LayerId = layerId,
            Selection = selection,
            OutputCrs = outputCrs
        };
    }

    /// <summary>Creates a reference from an inline GeoJSON FeatureCollection JSON string.</summary>
    public static HonuaLayerReference FromGeoJson(string geoJsonFeatureCollection, HonuaCrsReference? crs = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(geoJsonFeatureCollection);
        using var document = JsonDocument.Parse(geoJsonFeatureCollection);
        ValidateFeatureCollection(document.RootElement);
        return new HonuaLayerReference(HonuaLayerReferenceKind.InlineGeoJson)
        {
            InlineGeoJson = document.RootElement.GetRawText(),
            Crs = crs
        };
    }

    /// <summary>Creates a reference from an inline GeoJSON FeatureCollection <see cref="JsonElement"/>.</summary>
    public static HonuaLayerReference FromGeoJson(JsonElement featureCollection, HonuaCrsReference? crs = null)
    {
        ValidateFeatureCollection(featureCollection);
        return new HonuaLayerReference(HonuaLayerReferenceKind.InlineGeoJson)
        {
            InlineGeoJson = featureCollection.GetRawText(),
            Crs = crs
        };
    }

    /// <summary>Creates a reference to a materialized query-result identifier.</summary>
    public static HonuaLayerReference FromQueryResult(string queryResultId, string? where = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(queryResultId);
        return new HonuaLayerReference(HonuaLayerReferenceKind.QueryResult)
        {
            QueryResultId = queryResultId.Trim(),
            Where = where
        };
    }

    /// <summary>Creates a reference from an upstream artifact or feature-stream reference string.</summary>
    public static HonuaLayerReference FromArtifact(
        string artifactReference,
        string inputKey = "input",
        HonuaCrsReference? crs = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputKey);
        return new HonuaLayerReference(HonuaLayerReferenceKind.ArtifactRef)
        {
            ArtifactReference = artifactReference.Trim(),
            InputKey = inputKey.Trim(),
            Crs = crs
        };
    }

    /// <summary>Creates a downstream layer reference directly from an upstream OGC Processes results document.</summary>
    public static HonuaLayerReference FromResult(
        HonuaProcessResults results,
        string? outputId = null,
        HonuaCrsReference? crs = null)
    {
        ArgumentNullException.ThrowIfNull(results);
        return FromArtifact(FindLayerUri(results.Outputs, outputId), "input", crs);
    }

    private static void ValidateFeatureCollection(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty("type", out var typeProp) ||
            typeProp.GetString() != "FeatureCollection" ||
            !element.TryGetProperty("features", out var featuresProp) ||
            featuresProp.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("Expected a GeoJSON FeatureCollection object with a features array.");
        }
    }
}
