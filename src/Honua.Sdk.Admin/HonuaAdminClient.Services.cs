// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists all admin services by walking every catalog page.</summary>
    public Task<IReadOnlyList<ServiceSummary>> ListServicesAsync(CancellationToken cancellationToken = default)
        => AdminCatalogWalker.ReadAllAsync(
            (pageNumber, token) => ReadServiceSliceAsync(pageNumber, token),
            cancellationToken);

    /// <summary>Returns one page of admin services, including the count of every match.</summary>
    public async Task<ServiceListPage> ListServicesPageAsync(
        ServiceListQuery? query = null, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<ServiceListPage>(
            $"{ApiPrefix}/services/{AdminCatalogQuery.ForServices(query)}",
            HonuaAdminJsonContext.Default.ApiResponseServiceListPage,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListServicesPage");
    }

    private async Task<AdminCatalogWalker.Slice<ServiceSummary>> ReadServiceSliceAsync(
        int pageNumber, CancellationToken cancellationToken)
    {
        var page = await ListServicesPageAsync(new ServiceListQuery { Page = pageNumber }, cancellationToken)
            .ConfigureAwait(false);
        return new AdminCatalogWalker.Slice<ServiceSummary>(page.Items, page.Page, page.Total);
    }

    /// <summary>Gets the settings for a named service.</summary>
    public async Task<ServiceSettingsResponse> GetServiceSettingsAsync(string serviceName, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<ServiceSettingsResponse>(
            $"{ApiPrefix}/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/settings",
            HonuaAdminJsonContext.Default.ApiResponseServiceSettingsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null service settings.", "GetServiceSettings");
    }

    /// <summary>Updates the enabled protocols for a service.</summary>
    public async Task<ServiceSettingsResponse> UpdateProtocolsAsync(string serviceName, IReadOnlyList<string> protocols, CancellationToken cancellationToken = default)
    {
        var body = new UpdateProtocolsRequest { EnabledProtocols = [.. protocols] };
        var data = await PutAsync<ServiceSettingsResponse>(
            $"{ApiPrefix}/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/protocols",
            body,
            HonuaAdminJsonContext.Default.UpdateProtocolsRequest,
            HonuaAdminJsonContext.Default.ApiResponseServiceSettingsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateProtocols");
    }

    /// <summary>Updates MapServer settings for a service.</summary>
    public async Task<ServiceSettingsResponse> UpdateMapServerSettingsAsync(string serviceName, UpdateMapServerSettingsRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<ServiceSettingsResponse>(
            $"{ApiPrefix}/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/mapserver",
            request,
            HonuaAdminJsonContext.Default.UpdateMapServerSettingsRequest,
            HonuaAdminJsonContext.Default.ApiResponseServiceSettingsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateMapServerSettings");
    }

    /// <summary>Updates the access policy for a service.</summary>
    public async Task<ServiceSettingsResponse> UpdateAccessPolicyAsync(string serviceName, UpdateAccessPolicyRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<ServiceSettingsResponse>(
            $"{ApiPrefix}/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/access-policy",
            request,
            HonuaAdminJsonContext.Default.UpdateAccessPolicyRequest,
            HonuaAdminJsonContext.Default.ApiResponseServiceSettingsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateAccessPolicy");
    }

    /// <summary>Updates time-info settings for a service.</summary>
    public async Task<ServiceSettingsResponse> UpdateTimeInfoAsync(string serviceName, UpdateTimeInfoRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<ServiceSettingsResponse>(
            $"{ApiPrefix}/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/timeinfo",
            request,
            HonuaAdminJsonContext.Default.UpdateTimeInfoRequest,
            HonuaAdminJsonContext.Default.ApiResponseServiceSettingsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateTimeInfo");
    }

    /// <summary>Updates metadata for the layer at a service layer index.</summary>
    public async Task<LayerMetadataResponse> UpdateLayerMetadataAsync(string serviceName, int serviceLayerIndex, UpdateLayerMetadataRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<LayerMetadataResponse>(
            $"{ApiPrefix}/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/layers/{serviceLayerIndex}/metadata",
            request,
            HonuaAdminJsonContext.Default.UpdateLayerMetadataRequest,
            HonuaAdminJsonContext.Default.ApiResponseLayerMetadataResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateLayerMetadata");
    }
}
