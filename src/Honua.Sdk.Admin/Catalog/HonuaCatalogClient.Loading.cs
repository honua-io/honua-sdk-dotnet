// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private async Task<ServiceSummary[]> ReadServiceSummariesAsync(string? nameQuery, CancellationToken cancellationToken)
    {
        var services = await AdminCatalogWalker.ReadAllAsync(
            (pageNumber, token) => ReadServiceSliceAsync(pageNumber, nameQuery, token),
            cancellationToken).ConfigureAwait(false);
        return [.. services];
    }

    private async Task<AdminCatalogWalker.Slice<ServiceSummary>> ReadServiceSliceAsync(
        int pageNumber, string? nameQuery, CancellationToken cancellationToken)
    {
        var page = await GetAdminEnvelopeAsync<ServiceListPage>(
            $"{ApiPrefix}/services/{AdminCatalogQuery.ForServices(new ServiceListQuery { Page = pageNumber, NameQuery = nameQuery })}",
            HonuaAdminJsonContext.Default.ApiResponseServiceListPage,
            cancellationToken).ConfigureAwait(false) ?? throw new HonuaAdminOperationException("Server returned no data.", "ListServices");
        return new AdminCatalogWalker.Slice<ServiceSummary>(page.Items, page.Page, page.Total);
    }

    private async Task<CatalogServiceLoadResult> LoadServicesAsync(
        string? nameQuery,
        CancellationToken cancellationToken)
    {
        var summaries = await ReadServiceSummariesAsync(nameQuery, cancellationToken).ConfigureAwait(false);

        var services = new List<CatalogService>(summaries.Length);
        var featureServerInfo = new Dictionary<string, CatalogFeatureServerServiceInfo?>(StringComparer.OrdinalIgnoreCase);
        foreach (var summary in summaries.OrderBy(static service => service.ServiceName, StringComparer.OrdinalIgnoreCase))
        {
            var isFeatureServer = HasServiceType(summary.EnabledProtocols, FeatureServerProtocol);
            var serviceInfo = isFeatureServer
                ? await GetFeatureServerServiceInfoOrNullAsync(summary.ServiceName, cancellationToken).ConfigureAwait(false)
                : null;

            if (isFeatureServer)
            {
                featureServerInfo[summary.ServiceName] = serviceInfo;
            }

            services.Add(BuildCatalogService(summary, serviceInfo));
        }

        return new CatalogServiceLoadResult(services.AsReadOnly(), featureServerInfo);
    }

    private async Task<IReadOnlyList<CatalogLayer>> LoadLayersAsync(
        CatalogServiceLoadResult serviceLoad,
        CatalogQueryOptions options,
        CancellationToken cancellationToken)
    {
        var layers = new List<CatalogLayer>();
        foreach (var service in serviceLoad.Services.Where(service => MatchesAny(service.ServiceTypes, options.ServiceTypes)))
        {
            layers.AddRange(await LoadServiceLayersAsync(serviceLoad, service, cancellationToken).ConfigureAwait(false));
        }

        return layers.AsReadOnly();
    }

    private async Task<IReadOnlyList<CatalogLayer>> LoadServiceLayersAsync(
        CatalogServiceLoadResult serviceLoad, CatalogService service, CancellationToken cancellationToken)
    {
        if (!HasServiceType(service.ServiceTypes, FeatureServerProtocol))
        {
            return await ListPublishedLayersAsync(service, cancellationToken).ConfigureAwait(false);
        }

        var layers = new List<CatalogLayer>();
        foreach (var layerSummary in serviceLoad.GetFeatureServerInfo(service)?.LayersAndTables ?? [])
        {
            var layer = await GetFeatureServerLayerInfoOrNullAsync(service.Name, layerSummary.Id, cancellationToken).ConfigureAwait(false);
            if (layer is not null)
            {
                layers.Add(BuildCatalogLayer(service, layer));
            }
        }

        return layers;
    }

    private async Task<CatalogSearchResult> SearchLayerPageFromSummariesAsync(
        CatalogServiceLoadResult serviceLoad,
        CatalogQueryOptions options,
        CancellationToken cancellationToken)
    {
        var offset = options.Offset.GetValueOrDefault();
        var limit = options.Limit.GetValueOrDefault();
        var items = new List<CatalogItem>(limit);
        var totalCount = 0;

        foreach (var service in EnumerateServicesForLayerSummaryPage(serviceLoad, options))
        {
            if (!MatchesAny(service.ServiceTypes, options.ServiceTypes))
            {
                continue;
            }

            foreach (var layer in await LoadServiceLayersAsync(serviceLoad, service, cancellationToken).ConfigureAwait(false))
            {
                if (totalCount >= offset && items.Count < limit)
                {
                    items.Add(ToItem(layer));
                }

                totalCount++;
            }
        }

        return new CatalogSearchResult
        {
            Items = items.AsReadOnly(),
            TotalCount = totalCount,
            Offset = offset,
            NextOffset = limit + offset < totalCount ? limit + offset : null
        };
    }

    private async Task<CatalogFeatureServerServiceInfo?> GetFeatureServerServiceInfoOrNullAsync(
        string serviceName,
        CancellationToken cancellationToken)
    {
        var url = $"/rest/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/FeatureServer?f=json";
        try
        {
            return await GetFeatureServerAsync(url, HonuaAdminJsonContext.Default.CatalogFeatureServerServiceInfo, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HonuaAdminApiException ex) when (ex.FailureKind == HonuaFailureKind.NotFound)
        {
            return null;
        }
    }

    private async Task<CatalogFeatureServerLayerInfo?> GetFeatureServerLayerInfoOrNullAsync(
        string serviceName,
        int layerId,
        CancellationToken cancellationToken)
    {
        var url = $"/rest/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/FeatureServer/{layerId}?f=json";
        try
        {
            return await GetFeatureServerAsync(url, HonuaAdminJsonContext.Default.CatalogFeatureServerLayerInfo, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HonuaAdminApiException ex) when (ex.FailureKind == HonuaFailureKind.NotFound)
        {
            return null;
        }
    }

    private sealed class CatalogServiceLoadResult
    {
        public CatalogServiceLoadResult(
            IReadOnlyList<CatalogService> services,
            IReadOnlyDictionary<string, CatalogFeatureServerServiceInfo?> featureServerInfoByServiceName)
        {
            Services = services;
            FeatureServerInfoByServiceName = featureServerInfoByServiceName;
        }

        public IReadOnlyList<CatalogService> Services { get; }

        private IReadOnlyDictionary<string, CatalogFeatureServerServiceInfo?> FeatureServerInfoByServiceName { get; }

        public CatalogFeatureServerServiceInfo? GetFeatureServerInfo(CatalogService service)
            => FeatureServerInfoByServiceName.TryGetValue(service.Name, out var serviceInfo) ? serviceInfo : null;
    }
}
