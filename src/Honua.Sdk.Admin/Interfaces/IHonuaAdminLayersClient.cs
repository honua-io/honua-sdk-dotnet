// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Published-layer administration plus PostGIS table discovery for a
/// secure connection.
/// </summary>
public interface IHonuaAdminLayersClient
{
    /// <summary>
    /// Lists published layers for a connection.
    /// </summary>
    Task<IReadOnlyList<PublishedLayerSummary>> ListLayersAsync(string connectionId, string? serviceName = null, CancellationToken cancellationToken = default);

    /// <summary>Returns one page of layers published on a connection.</summary>
    Task<PublishedLayerPage> ListLayersPageAsync(
        string connectionId, LayerListQuery? query = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException(
            "Use HonuaAdminClient to read one page of published layers.");

    /// <summary>
    /// Publishes a PostGIS table as a layer, waiting for the background job when the server queues a large table.
    /// </summary>
    Task<PublishedLayerSummary> PublishLayerAsync(string connectionId, PublishLayerRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the progress and outcome of a background layer publish job.
    /// </summary>
    Task<LayerPublishJobStatus> GetLayerPublishJobAsync(string connectionId, string jobId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables or disables a specific layer.
    /// </summary>
    Task<PublishedLayerSummary> SetLayerEnabledAsync(string connectionId, int layerId, bool enabled, string? serviceName = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enables or disables all layers for a service.
    /// </summary>
    Task<IReadOnlyList<PublishedLayerSummary>> SetServiceLayersEnabledAsync(string connectionId, bool enabled, string? serviceName = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discovers PostGIS tables available on a connection.
    /// </summary>
    Task<TableDiscoveryResponse> DiscoverTablesAsync(string connectionId, CancellationToken cancellationToken = default);
}
