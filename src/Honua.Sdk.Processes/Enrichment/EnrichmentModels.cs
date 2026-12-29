// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Processes.Enrichment;

/// <summary>Response from <c>GET /api/enrich/catalog</c>.</summary>
public sealed record EnrichmentCatalogResponse
{
    /// <summary>Configured enrichment datasets available to callers.</summary>
    [JsonPropertyName("datasets")]
    public IReadOnlyList<EnrichmentDatasetDescriptor> Datasets { get; init; } = [];
}

/// <summary>Descriptor for a configured enrichment dataset.</summary>
public sealed record EnrichmentDatasetDescriptor
{
    /// <summary>Dataset lookup key.</summary>
    [JsonPropertyName("key")]
    public string Key { get; init; } = string.Empty;

    /// <summary>Optional display name.</summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    /// <summary>Optional dataset category.</summary>
    [JsonPropertyName("category")]
    public string? Category { get; init; }

    /// <summary>Default spatial join predicate.</summary>
    [JsonPropertyName("defaultPredicate")]
    public string DefaultPredicate { get; init; } = "intersects";

    /// <summary>Attribute names carried onto enriched features.</summary>
    [JsonPropertyName("attributes")]
    public IReadOnlyList<string> Attributes { get; init; } = [];
}

/// <summary>Response from <c>GET /api/enrich/datasets</c>.</summary>
public sealed record EnrichmentDatasetsResponse
{
    /// <summary>Managed enrichment datasets visible to the caller's edition.</summary>
    [JsonPropertyName("datasets")]
    public IReadOnlyList<EnrichmentDatasetMetadata> Datasets { get; init; } = [];
}

/// <summary>Metadata for a single managed enrichment dataset.</summary>
public sealed record EnrichmentDatasetMetadata
{
    /// <summary>Dataset identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Human-readable dataset title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Dataset category.</summary>
    [JsonPropertyName("category")]
    public string Category { get; init; } = string.Empty;

    /// <summary>Backing storage layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Optional geometry type name.</summary>
    [JsonPropertyName("geometryType")]
    public string? GeometryType { get; init; }

    /// <summary>Attributes available for enrichment.</summary>
    [JsonPropertyName("attributes")]
    public IReadOnlyList<string> Attributes { get; init; } = [];

    /// <summary>Default spatial predicate.</summary>
    [JsonPropertyName("defaultPredicate")]
    public string DefaultPredicate { get; init; } = "intersects";

    /// <summary>Optional default distance in meters for <c>dwithin</c> joins.</summary>
    [JsonPropertyName("distanceMeters")]
    public double? DistanceMeters { get; init; }

    /// <summary>Optional provenance note.</summary>
    [JsonPropertyName("provenance")]
    public string? Provenance { get; init; }

    /// <summary>Attribution text callers should display.</summary>
    [JsonPropertyName("attribution")]
    public string? Attribution { get; init; }

    /// <summary>Optional license identifier.</summary>
    [JsonPropertyName("license")]
    public string? License { get; init; }

    /// <summary>Minimum edition required to access the dataset.</summary>
    [JsonPropertyName("minimumEdition")]
    public string MinimumEdition { get; init; } = string.Empty;

    /// <summary>Dataset source classification (<c>managed</c> or configured).</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;
}

/// <summary>Request body for <c>POST /api/enrich</c>.</summary>
public sealed record EnrichmentRequest
{
    /// <summary>Optional managed enrichment dataset identifier.</summary>
    [JsonPropertyName("datasetId")]
    public string? DatasetId { get; init; }

    /// <summary>Optional configured enrichment dataset key.</summary>
    [JsonPropertyName("datasetKey")]
    public string? DatasetKey { get; init; }

    /// <summary>Optional registered source layer identifier.</summary>
    [JsonPropertyName("sourceLayerId")]
    public int? SourceLayerId { get; init; }

    /// <summary>Optional SQL filter applied to source features.</summary>
    [JsonPropertyName("where")]
    public string? Where { get; init; }

    /// <summary>Optional enrichment method.</summary>
    [JsonPropertyName("method")]
    public string? Method { get; init; }

    /// <summary>Optional spatial predicate override.</summary>
    [JsonPropertyName("predicate")]
    public string? Predicate { get; init; }

    /// <summary>Optional search distance in meters for distance-based joins.</summary>
    [JsonPropertyName("distanceMeters")]
    public double? DistanceMeters { get; init; }

    /// <summary>Optional subset of output field names.</summary>
    [JsonPropertyName("outputFields")]
    public IReadOnlyList<string>? OutputFields { get; init; }

    /// <summary>Optional carried attribute names.</summary>
    [JsonPropertyName("attributes")]
    public IReadOnlyList<string>? Attributes { get; init; }

    /// <summary>Optional aggregate specifications.</summary>
    [JsonPropertyName("aggregates")]
    public IReadOnlyList<EnrichmentAggregate>? Aggregates { get; init; }

    /// <summary>Optional inline GeoJSON feature payload.</summary>
    [JsonPropertyName("features")]
    public JsonElement? Features { get; init; }
}

/// <summary>Aggregate computation requested during data enrichment.</summary>
public sealed record EnrichmentAggregate
{
    /// <summary>Statistic type (e.g. <c>sum</c>, <c>mean</c>, <c>count</c>).</summary>
    [JsonPropertyName("statisticType")]
    public string? StatisticType { get; init; }

    /// <summary>Target attribute field name.</summary>
    [JsonPropertyName("onField")]
    public string? OnField { get; init; }

    /// <summary>Optional output field alias.</summary>
    [JsonPropertyName("outName")]
    public string? OutName { get; init; }
}

/// <summary>GeoJSON response returned by <c>POST /api/enrich</c>.</summary>
public sealed record EnrichmentResult
{
    /// <summary>Parsed GeoJSON root element including any attribution foreign members.</summary>
    public JsonElement GeoJson { get; init; }
}
