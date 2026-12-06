// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Service-level administration: list services, read and update service settings
/// (protocols, MapServer rendering, access policy, time info, and layer metadata).
/// </summary>
public interface IHonuaAdminServicesClient
{
    /// <summary>
    /// Lists all registered services.
    /// </summary>
    Task<IReadOnlyList<ServiceSummary>> ListServicesAsync(CancellationToken cancellationToken = default);

    /// <summary>Returns one page of admin services, including the count of every match.</summary>
    Task<ServiceListPage> ListServicesPageAsync(
        ServiceListQuery? query = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException(
            "Use HonuaAdminClient to read one page of admin services.");

    /// <summary>
    /// Gets the settings for a specific service.
    /// </summary>
    Task<ServiceSettingsResponse> GetServiceSettingsAsync(string serviceName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the enabled protocols for a service.
    /// </summary>
    Task<ServiceSettingsResponse> UpdateProtocolsAsync(string serviceName, IReadOnlyList<string> protocols, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the MapServer rendering settings for a service.
    /// </summary>
    Task<ServiceSettingsResponse> UpdateMapServerSettingsAsync(string serviceName, UpdateMapServerSettingsRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the access policy for a service.
    /// </summary>
    Task<ServiceSettingsResponse> UpdateAccessPolicyAsync(string serviceName, UpdateAccessPolicyRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates temporal metadata for a service.
    /// </summary>
    Task<ServiceSettingsResponse> UpdateTimeInfoAsync(string serviceName, UpdateTimeInfoRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates metadata for the layer at a service layer index.
    /// </summary>
    Task<LayerMetadataResponse> UpdateLayerMetadataAsync(string serviceName, int serviceLayerIndex, UpdateLayerMetadataRequest request, CancellationToken cancellationToken = default);
}
