// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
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
            cancellationToken).ConfigureAwait(false) ?? new ServiceListPage();
        return new AdminCatalogWalker.Slice<ServiceSummary>(page.Items, page.Page, page.PageSize, page.Total);
    }

    private async Task<CatalogServiceLoadResult> LoadServicesAsync(
        CatalogMetadataIndex metadata,
        CancellationToken cancellationToken,
        string? nameQuery = null)
    {
        var summaries = await ReadServiceSummariesAsync(nameQuery, cancellationToken).ConfigureAwait(false);

        var services = new List<CatalogService>(summaries.Length);
        var featureServerInfo = new Dictionary<string, CatalogFeatureServerServiceInfo?>(StringComparer.OrdinalIgnoreCase);
        foreach (var summary in summaries.OrderBy(static service => service.ServiceName, StringComparer.OrdinalIgnoreCase))
        {
            var serviceMetadata = metadata.FindService(summary.ServiceName);
            var isFeatureServer = HasServiceType(summary.EnabledProtocols, FeatureServerProtocol);
            var serviceInfo = isFeatureServer
                ? await GetFeatureServerServiceInfoOrNullAsync(summary.ServiceName, cancellationToken).ConfigureAwait(false)
                : null;

            if (isFeatureServer)
            {
                featureServerInfo[summary.ServiceName] = serviceInfo;
            }

            services.Add(BuildCatalogService(summary, serviceInfo, serviceMetadata));
        }

        return new CatalogServiceLoadResult(services.AsReadOnly(), featureServerInfo);
    }

    private async Task<IReadOnlyList<CatalogLayer>> LoadLayersAsync(
        CatalogServiceLoadResult serviceLoad,
        CatalogMetadataIndex metadata,
        CancellationToken cancellationToken)
    {
        var layers = new List<CatalogLayer>();
        foreach (var service in serviceLoad.Services)
        {
            if (!HasServiceType(service.ServiceTypes, FeatureServerProtocol))
            {
                continue;
            }

            var serviceInfo = serviceLoad.GetFeatureServerInfo(service);
            if (serviceInfo?.Layers is not { Count: > 0 })
            {
                continue;
            }

            foreach (var layerSummary in serviceInfo.Layers)
            {
                var layer = await GetFeatureServerLayerInfoOrNullAsync(service.Name, layerSummary.Id, cancellationToken).ConfigureAwait(false);
                if (layer is not null)
                {
                    layers.Add(BuildCatalogLayer(service, layer, metadata));
                }
            }
        }

        return layers.AsReadOnly();
    }

    private async Task<CatalogSearchResult> SearchLayerPageFromSummariesAsync(
        CatalogServiceLoadResult serviceLoad,
        CatalogMetadataIndex metadata,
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

            var serviceInfo = serviceLoad.GetFeatureServerInfo(service);
            if (serviceInfo?.Layers is not { Count: > 0 })
            {
                continue;
            }

            foreach (var layerSummary in serviceInfo.Layers)
            {
                var layer = await GetFeatureServerLayerInfoOrNullAsync(service.Name, layerSummary.Id, cancellationToken)
                    .ConfigureAwait(false);
                if (layer is null)
                {
                    continue;
                }

                if (totalCount >= offset && items.Count < limit)
                {
                    items.Add(ToItem(BuildCatalogLayer(service, layer, metadata)));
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

    private async Task<CatalogMetadataIndex> LoadMetadataIndexAsync(CancellationToken cancellationToken)
    {
        var services = await ListMetadataResourcesByKindAsync(CatalogMetadataKinds.Service, cancellationToken).ConfigureAwait(false);
        var layers = await ListMetadataResourcesByKindAsync(CatalogMetadataKinds.Layer, cancellationToken).ConfigureAwait(false);
        var groups = await ListMetadataResourcesByKindAsync(CatalogMetadataKinds.Group, cancellationToken).ConfigureAwait(false);
        var sourceDescriptors = await ListMetadataResourcesByKindAsync(CatalogMetadataKinds.SourceDescriptor, cancellationToken).ConfigureAwait(false);
        return new CatalogMetadataIndex(services, layers, groups, sourceDescriptors);
    }

    private async Task<IReadOnlyList<MetadataResource>> ListMetadataResourcesByKindAsync(
        string kind,
        CancellationToken cancellationToken)
    {
        var query = BuildQuery(("kind", kind));
        return await GetAdminEnvelopeAsync<MetadataResource[]>(
            $"{ApiPrefix}/metadata/resources{query}",
            HonuaAdminJsonContext.Default.ApiResponseMetadataResourceArray,
            cancellationToken).ConfigureAwait(false) ?? [];
    }

    private async Task<MetadataResource?> GetMetadataResourceOrNullAsync(
        string kind,
        string ns,
        string name,
        CancellationToken cancellationToken)
    {
        // Confirm the requested kind through its listing so unsupported APIs stay errors.
        var resources = await ListMetadataResourcesByKindAsync(kind, cancellationToken).ConfigureAwait(false);
        return resources.FirstOrDefault(resource =>
            string.Equals(resource.Metadata?.Namespace, ns, StringComparison.Ordinal)
            && string.Equals(resource.Metadata?.Name, name, StringComparison.Ordinal));
    }

    private async Task<CatalogFeatureServerServiceInfo?> GetFeatureServerServiceInfoOrNullAsync(
        string serviceName,
        CancellationToken cancellationToken)
    {
        var url = $"/rest/services/{HonuaPathSegment.Escape(serviceName, nameof(serviceName))}/FeatureServer?f=json";
        try
        {
            return await GetRawAsync(url, HonuaAdminJsonContext.Default.CatalogFeatureServerServiceInfo, cancellationToken)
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
            return await GetRawAsync(url, HonuaAdminJsonContext.Default.CatalogFeatureServerLayerInfo, cancellationToken)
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

    private sealed class CatalogMetadataIndex
    {
        public static CatalogMetadataIndex Empty { get; } = new([], [], [], []);

        private readonly Dictionary<string, MetadataResource> _services;
        private readonly Dictionary<string, MetadataResource> _layers;

        public CatalogMetadataIndex(
            IReadOnlyList<MetadataResource> services,
            IReadOnlyList<MetadataResource> layers,
            IReadOnlyList<MetadataResource> groups,
            IReadOnlyList<MetadataResource> sourceDescriptors)
        {
            _services = BuildServiceIndex(services);
            _layers = BuildLayerIndex(layers);
            Groups = groups;
            SourceDescriptors = sourceDescriptors;
        }

        public IReadOnlyList<MetadataResource> Groups { get; }

        public IReadOnlyList<MetadataResource> SourceDescriptors { get; }

        public MetadataResource? FindService(string serviceName)
            => _services.TryGetValue(NormalizeKey(serviceName), out var resource) ? resource : null;

        public MetadataResource? FindLayer(string serviceName, int layerId, string layerName)
        {
            var keys = new[]
            {
                $"{serviceName}/{layerId.ToString(CultureInfo.InvariantCulture)}",
                $"{serviceName}/{layerName}",
                layerId.ToString(CultureInfo.InvariantCulture),
                layerName
            };

            foreach (var key in keys)
            {
                if (_layers.TryGetValue(NormalizeKey(key), out var resource))
                {
                    return resource;
                }
            }

            return null;
        }

        private static Dictionary<string, MetadataResource> BuildServiceIndex(IReadOnlyList<MetadataResource> resources)
        {
            var index = new Dictionary<string, MetadataResource>(StringComparer.OrdinalIgnoreCase);
            foreach (var resource in resources)
            {
                AddIndexValue(index, resource, resource.Metadata?.Name);
                AddIndexValue(index, resource, resource.Metadata?.Id);
                AddIndexValue(index, resource, GetSpecString(resource.Spec, "serviceName", "name"));
            }

            return index;
        }

        private static Dictionary<string, MetadataResource> BuildLayerIndex(IReadOnlyList<MetadataResource> resources)
        {
            var index = new Dictionary<string, MetadataResource>(StringComparer.OrdinalIgnoreCase);
            foreach (var resource in resources)
            {
                var serviceName = GetSpecString(resource.Spec, "serviceName", "serviceId");
                var layerId = GetSpecInt(resource.Spec, "layerId", "id");
                var name = FirstNonWhiteSpace(resource.Metadata?.Name, GetSpecString(resource.Spec, "layerName", "name"));

                AddIndexValue(index, resource, resource.Metadata?.Name);
                AddIndexValue(index, resource, resource.Metadata?.Id);
                AddIndexValue(index, resource, name);

                if (!string.IsNullOrWhiteSpace(serviceName))
                {
                    AddIndexValue(index, resource, $"{serviceName}/{name}");
                    if (layerId.HasValue)
                    {
                        AddIndexValue(index, resource, $"{serviceName}/{layerId.Value.ToString(CultureInfo.InvariantCulture)}");
                    }
                }

                if (layerId.HasValue)
                {
                    AddIndexValue(index, resource, layerId.Value.ToString(CultureInfo.InvariantCulture));
                }
            }

            return index;
        }

        private static void AddIndexValue(
            Dictionary<string, MetadataResource> index,
            MetadataResource resource,
            string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                index.TryAdd(NormalizeKey(value), resource);
            }
        }

        private static string NormalizeKey(string value) => value.Trim().ToUpperInvariant();
    }
}
