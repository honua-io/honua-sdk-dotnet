// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Admin.Catalog;

/// <summary>
/// Client interface for portal and catalog discovery over Honua Server metadata.
/// </summary>
public interface IHonuaCatalogClient
{
    /// <summary>
    /// Searches services and layers by default. Explicit group/source-descriptor kinds
    /// and metadata filters require the legacy metadata-resource API; server errors propagate.
    /// </summary>
    Task<CatalogSearchResult> SearchAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists published services.
    /// </summary>
    Task<IReadOnlyList<CatalogService>> ListServicesAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one published service by name.
    /// </summary>
    Task<CatalogService?> GetServiceAsync(string serviceName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists layers discovered from service metadata.
    /// </summary>
    Task<IReadOnlyList<CatalogLayer>> ListLayersAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one layer by service name and layer ID.
    /// </summary>
    Task<CatalogLayer?> GetLayerAsync(string serviceName, int layerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists metadata-backed catalog groups.
    /// </summary>
    Task<IReadOnlyList<CatalogGroup>> ListGroupsAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one metadata-backed catalog group.
    /// </summary>
    Task<CatalogGroup?> GetGroupAsync(string ns, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists metadata-backed saved SDK source descriptors.
    /// </summary>
    Task<IReadOnlyList<CatalogSourceDescriptor>> ListSourceDescriptorsAsync(CatalogQueryOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets one metadata-backed saved SDK source descriptor.
    /// </summary>
    Task<CatalogSourceDescriptor?> GetSourceDescriptorAsync(string ns, string name, CancellationToken cancellationToken = default);
}
