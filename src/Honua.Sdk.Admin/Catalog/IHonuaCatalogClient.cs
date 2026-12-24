// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Admin.Catalog;

/// <summary>
/// Client interface for portal and catalog discovery over Honua Server metadata.
/// </summary>
public interface IHonuaCatalogClient
{
    /// <summary>Searches services and layers.</summary>
    Task<CatalogSearchResult> SearchAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists published services.
    /// </summary>
    Task<IReadOnlyList<CatalogService>> ListServicesAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one published service by name.
    /// </summary>
    Task<CatalogService?> GetServiceAsync(string serviceName, CancellationToken cancellationToken = default);

    /// <summary>Lists the layers and tables of every service, and fails when those of one service cannot be read.</summary>
    Task<IReadOnlyList<CatalogLayer>> ListLayersAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one layer by service name and layer ID.
    /// </summary>
    Task<CatalogLayer?> GetLayerAsync(string serviceName, int layerId, CancellationToken cancellationToken = default);
}
