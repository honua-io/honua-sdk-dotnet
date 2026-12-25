// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

/// <summary>
/// Client interface for the Honua FeatureServer (GeoServices) feature edit API.
/// </summary>
public interface IHonuaFeatureServerEditClient
{
    /// <summary>
    /// Gets FeatureServer edit capabilities for a layer.
    /// </summary>
    Task<FeatureEditCapabilities> GetEditCapabilitiesAsync(string serviceId, int layerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies add, update, and delete feature edits using the FeatureServer <c>applyEdits</c> endpoint.
    /// </summary>
    Task<FeatureServerEditResponse> ApplyEditsAsync(
        string serviceId,
        int layerId,
        FeatureServerEditRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds features using the FeatureServer <c>applyEdits</c> endpoint.
    /// </summary>
    Task<FeatureServerEditResponse> AddFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<FeatureServerFeature> features,
        bool rollbackOnFailure = true,
        string? gdbVersion = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates features using the FeatureServer <c>applyEdits</c> endpoint.
    /// </summary>
    Task<FeatureServerEditResponse> UpdateFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<FeatureServerFeature> features,
        bool rollbackOnFailure = true,
        string? gdbVersion = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes features using the FeatureServer <c>applyEdits</c> endpoint.
    /// </summary>
    Task<FeatureServerEditResponse> DeleteFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<long> objectIds,
        bool rollbackOnFailure = true,
        string? gdbVersion = null,
        CancellationToken cancellationToken = default);
}
