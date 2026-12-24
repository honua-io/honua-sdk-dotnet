// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Admin.Catalog;

/// <summary>
/// Catalog item categories returned by the portal and catalog discovery client.
/// </summary>
public enum CatalogItemKind
{
    /// <summary>A published service.</summary>
    Service = 0,

    /// <summary>A layer within a published service.</summary>
    Layer = 1,
}

/// <summary>
/// Catalog sort fields supported by the SDK client.
/// </summary>
public enum CatalogSortBy
{
    /// <summary>Sort by display name.</summary>
    Name = 0,

    /// <summary>Sort by catalog item kind.</summary>
    Kind = 1,

    /// <summary>Sort by owning service name.</summary>
    ServiceName = 2,
}

/// <summary>
/// Catalog sort direction.
/// </summary>
public enum CatalogSortDirection
{
    /// <summary>Ascending sort order.</summary>
    Ascending = 0,

    /// <summary>Descending sort order.</summary>
    Descending = 1
}

/// <summary>
/// Search, filter, paging, and sorting options for catalog operations.
/// </summary>
public sealed record CatalogQueryOptions
{
    /// <summary>Free-text search applied to names, descriptions, geometry types, protocols and capabilities.</summary>
    public string? Query { get; init; }

    /// <summary>Catalog item kinds to include. Defaults to services and layers.</summary>
    public IReadOnlyList<CatalogItemKind>? Kinds { get; init; }

    /// <summary>
    /// Service protocol or service type filters. Any per-service protocol identifier is accepted —
    /// FeatureServer, MapServer, ImageServer, GPServer, VectorTileServer, OgcFeatures,
    /// OGC-API-Maps, OGC-API-Coverages, OGC-API-Tiles, Wfs20, Wms, Wmts, Wcs, OData, Grpc,
    /// Stac, SensorThings, Terrain or Elevation.
    /// </summary>
    public IReadOnlyList<string>? ServiceTypes { get; init; }

    /// <summary>Geometry type filters, such as Point, Polyline, Polygon, or esriGeometryPoint; None selects tables.</summary>
    public IReadOnlyList<string>? GeometryTypes { get; init; }

    /// <summary>Capability filters, such as Query, Create, Update, Delete, Attachments, Statistics, or FeatureServer.</summary>
    public IReadOnlyList<string>? Capabilities { get; init; }

    /// <summary>Zero-based result offset. Defaults to 0.</summary>
    public int? Offset { get; init; }

    /// <summary>Maximum number of results to return. A null value returns all filtered results.</summary>
    public int? Limit { get; init; }

    /// <summary>Field used to sort results.</summary>
    public CatalogSortBy SortBy { get; init; } = CatalogSortBy.Name;

    /// <summary>Sort direction.</summary>
    public CatalogSortDirection SortDirection { get; init; } = CatalogSortDirection.Ascending;
}

/// <summary>
/// Unified catalog search result.
/// </summary>
public sealed record CatalogSearchResult
{
    /// <summary>Filtered and paged catalog items.</summary>
    public IReadOnlyList<CatalogItem> Items { get; init; } = [];

    /// <summary>Total item count after filters and before paging.</summary>
    public int TotalCount { get; init; }

    /// <summary>Offset applied to this page.</summary>
    public int Offset { get; init; }

    /// <summary>Next offset when more results are available.</summary>
    public int? NextOffset { get; init; }
}

/// <summary>
/// Unified catalog item envelope.
/// </summary>
public sealed record CatalogItem
{
    /// <summary>Stable item identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Catalog item kind.</summary>
    public required CatalogItemKind Kind { get; init; }

    /// <summary>Display name.</summary>
    public required string Name { get; init; }

    /// <summary>Optional human-readable description.</summary>
    public string? Description { get; init; }

    /// <summary>Owning service name when the item belongs to a service.</summary>
    public string? ServiceName { get; init; }

    /// <summary>Layer ID when the item represents a layer.</summary>
    public int? LayerId { get; init; }

    /// <summary>Service protocol or service type values associated with the item.</summary>
    public IReadOnlyList<string> ServiceTypes { get; init; } = [];

    /// <summary>Capability values associated with the item.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>Geometry type when known.</summary>
    public string? GeometryType { get; init; }

    /// <summary>Spatial extent when known.</summary>
    public FeatureBoundingBox? Extent { get; init; }

    /// <summary>Service detail when <see cref="Kind"/> is <see cref="CatalogItemKind.Service"/>.</summary>
    public CatalogService? Service { get; init; }

    /// <summary>Layer detail when <see cref="Kind"/> is <see cref="CatalogItemKind.Layer"/>.</summary>
    public CatalogLayer? Layer { get; init; }
}

/// <summary>
/// Catalog service detail.
/// </summary>
public sealed record CatalogService
{
    /// <summary>Stable service identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Service name.</summary>
    public required string Name { get; init; }

    /// <summary>Service description.</summary>
    public string? Description { get; init; }

    /// <summary>Number of layers advertised by the service list endpoint.</summary>
    public int LayerCount { get; init; }

    /// <summary>Enabled service protocols.</summary>
    public IReadOnlyList<string> ServiceTypes { get; init; } = [];

    /// <summary>Service-level capabilities.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>A connection its layers are published on; others can hold more of its layers.</summary>
    public string? ConnectionId { get; init; }

    /// <summary>Geometry types of its layers; for a service without a FeatureServer, only when the query filters by geometry type.</summary>
    public IReadOnlyList<string> GeometryTypes { get; init; } = [];

    /// <summary>Service extent when available.</summary>
    public FeatureBoundingBox? Extent { get; init; }
}

/// <summary>
/// Catalog layer detail.
/// </summary>
public sealed record CatalogLayer
{
    /// <summary>Stable layer identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Owning service name.</summary>
    public required string ServiceName { get; init; }

    /// <summary>Layer ID within the service.</summary>
    public int LayerId { get; init; }

    /// <summary>Layer name.</summary>
    public required string Name { get; init; }

    /// <summary>Layer description.</summary>
    public string? Description { get; init; }

    /// <summary>Enabled service protocols on the owning service.</summary>
    public IReadOnlyList<string> ServiceTypes { get; init; } = [];

    /// <summary>Layer capabilities.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = [];

    /// <summary>Layer geometry type when known.</summary>
    public string? GeometryType { get; init; }

    /// <summary>Layer extent when known.</summary>
    public FeatureBoundingBox? Extent { get; init; }

    /// <summary>The FeatureServer source of the layer, or null when its service has no FeatureServer.</summary>
    public SourceDescriptor? SourceDescriptor { get; init; }
}
