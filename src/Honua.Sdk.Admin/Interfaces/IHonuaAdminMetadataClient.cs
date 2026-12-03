// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Metadata-resource administration: list, read, create, update and delete
/// metadata resources (kind/namespace/name addressed) with optimistic concurrency.
/// </summary>
public interface IHonuaAdminMetadataClient
{
    /// <summary>
    /// Lists metadata resources, optionally filtered by kind and namespace.
    /// </summary>
    Task<IReadOnlyList<MetadataResource>> ListMetadataResourcesAsync(string? kind = null, string? ns = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a specific metadata resource by its identifier.
    /// </summary>
    Task<(MetadataResource Resource, string? ETag)> GetMetadataResourceAsync(string kind, string ns, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new metadata resource.
    /// </summary>
    Task<MetadataResource> CreateMetadataResourceAsync(MetadataResource resource, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new metadata resource and returns transport metadata.
    /// </summary>
    Task<MetadataResourceResponse> CreateMetadataResourceWithResponseAsync(MetadataResource resource, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing metadata resource.
    /// </summary>
    Task<MetadataResource> UpdateMetadataResourceAsync(string kind, string ns, string name, MetadataResource resource, string? ifMatch = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing metadata resource and returns transport metadata.
    /// </summary>
    Task<MetadataResourceResponse> UpdateMetadataResourceWithResponseAsync(string kind, string ns, string name, MetadataResource resource, string? ifMatch = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a metadata resource.
    /// </summary>
    Task DeleteMetadataResourceAsync(string kind, string ns, string name, string? ifMatch = null, CancellationToken cancellationToken = default);
}
