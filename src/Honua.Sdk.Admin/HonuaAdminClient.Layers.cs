// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists all published layers for a connection by walking every catalog page.</summary>
    public Task<IReadOnlyList<PublishedLayerSummary>> ListLayersAsync(
        string connectionId, string? serviceName = null, CancellationToken cancellationToken = default)
        => AdminCatalogWalker.ReadAllAsync(
            (pageNumber, token) => ReadLayerSliceAsync(connectionId, serviceName, pageNumber, token),
            cancellationToken);

    /// <summary>Returns one page of layers published on a connection.</summary>
    public async Task<PublishedLayerPage> ListLayersPageAsync(
        string connectionId, LayerListQuery? query = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var data = await GetAsync<PublishedLayerPage>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/{AdminCatalogQuery.ForLayers(query)}",
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerPage,
            cancellationToken).ConfigureAwait(false);
        return data ?? new PublishedLayerPage();
    }

    private async Task<AdminCatalogWalker.Slice<PublishedLayerSummary>> ReadLayerSliceAsync(
        string connectionId, string? serviceName, int pageNumber, CancellationToken cancellationToken)
    {
        var page = await ListLayersPageAsync(
            connectionId,
            new LayerListQuery { Page = pageNumber, ServiceName = serviceName },
            cancellationToken).ConfigureAwait(false);
        return new AdminCatalogWalker.Slice<PublishedLayerSummary>(page.Items, page.Page, page.PageSize, page.Total);
    }

    /// <summary>Publishes a PostGIS table as a layer on a connection.</summary>
    public async Task<PublishedLayerSummary> PublishLayerAsync(string connectionId, PublishLayerRequest request, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var data = await PostAsync<PublishedLayerSummary>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/",
            request,
            HonuaAdminJsonContext.Default.PublishLayerRequest,
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerSummary,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null response.", "PublishLayer");
    }

    /// <summary>Enables or disables a specific published layer.</summary>
    public async Task<PublishedLayerSummary> SetLayerEnabledAsync(string connectionId, int layerId, bool enabled, string? serviceName = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var query = BuildQuery(("serviceName", serviceName));
        var body = new LayerEnabledRequest { Enabled = enabled };
        var data = await PutAsync<PublishedLayerSummary>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/{layerId}/enabled{query}",
            body,
            HonuaAdminJsonContext.Default.LayerEnabledRequest,
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerSummary,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null response.", "SetLayerEnabled");
    }

    /// <summary>Enables or disables all published layers for a service.</summary>
    public async Task<IReadOnlyList<PublishedLayerSummary>> SetServiceLayersEnabledAsync(string connectionId, bool enabled, string? serviceName = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var query = BuildQuery(("serviceName", serviceName));
        var body = new LayerEnabledRequest { Enabled = enabled };
        var data = await PutAsync<PublishedLayerSummary[]>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/enabled{query}",
            body,
            HonuaAdminJsonContext.Default.LayerEnabledRequest,
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerSummaryArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? [];
    }

    /// <summary>Discovers PostGIS tables available on a connection.</summary>
    public async Task<TableDiscoveryResponse> DiscoverTablesAsync(string connectionId, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var url = $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/tables";
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);

        var result = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.TableDiscoveryResponse);
        return result ?? throw new HonuaAdminOperationException("Server returned null discovery response.", "DiscoverTables");
    }
}
