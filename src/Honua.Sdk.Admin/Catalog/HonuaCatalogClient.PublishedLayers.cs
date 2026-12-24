// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private async Task<IReadOnlyList<CatalogService>> WithGeometryTypesAsync(
        IReadOnlyList<CatalogService> services, CatalogQueryOptions options, CancellationToken cancellationToken)
    {
        if (options.GeometryTypes is not { Count: > 0 })
        {
            return services;
        }

        var described = new List<CatalogService>(services.Count);
        foreach (var service in services)
        {
            if (HasServiceType(service.ServiceTypes, FeatureServerProtocol))
            {
                described.Add(service);
                continue;
            }

            var layers = await ListPublishedLayersAsync(service, cancellationToken).ConfigureAwait(false);
            described.Add(service with { GeometryTypes = NormalizeValues(layers.Select(layer => layer.GeometryType).OfType<string>()) });
        }

        return described;
    }

    // The admin list is the only one that names the layers of a service without a FeatureServer.
    private async Task<IReadOnlyList<CatalogLayer>> ListPublishedLayersAsync(CatalogService service, CancellationToken cancellationToken)
    {
        if (service.LayerCount == 0)
        {
            return [];
        }

        var layers = new List<PublishedLayerSummary>();
        if (service.ConnectionId is { Length: > 0 } namedConnection)
        {
            layers.AddRange(await _published.ListLayersAsync(namedConnection, service.Name, cancellationToken).ConfigureAwait(false));
        }

        if (layers.Count < service.LayerCount)
        {
            await AddLayersOfOtherConnectionsAsync(service, layers, cancellationToken).ConfigureAwait(false);
        }

        return [.. layers.Where(layer => layer.Enabled).Select(layer => BuildCatalogLayer(service, layer))];
    }

    // The service names one connection, although its layers can be published on several.
    private async Task AddLayersOfOtherConnectionsAsync(
        CatalogService service, List<PublishedLayerSummary> layers, CancellationToken cancellationToken)
    {
        var connections = await _published.ListConnectionsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in connections.Select(connection => connection.ConnectionId.ToString("D")))
        {
            if (!string.Equals(id, service.ConnectionId, StringComparison.OrdinalIgnoreCase))
            {
                layers.AddRange(await _published.ListLayersAsync(id, service.Name, cancellationToken).ConfigureAwait(false));
            }
        }
    }

    private static CatalogLayer BuildCatalogLayer(CatalogService service, PublishedLayerSummary layer)
    {
        var layerId = layer.ServiceLayerIndex ?? layer.LayerId;
        return new CatalogLayer
        {
            Id = $"{service.Name}/{layerId}",
            ServiceName = service.Name,
            LayerId = layerId,
            Name = layer.LayerName,
            Description = FirstNonWhiteSpace(layer.Description),
            ServiceTypes = service.ServiceTypes,
            Capabilities = service.ServiceTypes,
            GeometryType = NormalizeGeometryType(layer.GeometryType),
        };
    }
}
