// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    // The admin list is the only one that names the layers of a service without a FeatureServer.
    private async Task<IReadOnlyList<CatalogLayer>> ListPublishedLayersAsync(CatalogService service, CancellationToken cancellationToken)
    {
        if (service.LayerCount == 0)
        {
            return [];
        }

        IReadOnlyList<string> connectionIds = service.ConnectionId is { Length: > 0 } connectionId
            ? [connectionId]
            : [.. (await _published.ListConnectionsAsync(cancellationToken).ConfigureAwait(false)).Select(connection => connection.ConnectionId.ToString("D"))];
        var layers = new List<CatalogLayer>();
        foreach (var id in connectionIds)
        {
            var published = await _published.ListLayersAsync(id, service.Name, cancellationToken).ConfigureAwait(false);
            layers.AddRange(published.Where(layer => layer.Enabled).Select(layer => BuildCatalogLayer(service, layer)));
        }

        return layers;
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
