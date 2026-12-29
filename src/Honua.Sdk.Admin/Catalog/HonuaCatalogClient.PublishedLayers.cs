// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private static readonly string[] RasterProtocols = ["ImageServer", "Wcs", "OGC-API-Coverages", "Terrain", "Elevation"];

    private async Task<IReadOnlyList<CatalogService>> WithGeometryTypesAsync(
        CatalogServiceLoadResult serviceLoad, CatalogQueryOptions options, CancellationToken cancellationToken)
    {
        if (options.GeometryTypes is not { Count: > 0 })
        {
            return serviceLoad.Services;
        }

        var described = new List<CatalogService>(serviceLoad.Services.Count);
        foreach (var service in serviceLoad.Services)
        {
            if (serviceLoad.GetFeatureServerInfo(service)?.NamesEveryGeometryType == true || !MatchesAny(service.ServiceTypes, options.ServiceTypes))
            {
                described.Add(service);
                continue;
            }

            var layers = await LoadServiceLayersAsync(serviceLoad, service, cancellationToken).ConfigureAwait(false);
            described.Add(service with { GeometryTypes = NormalizeValues(layers.Select(layer => layer.GeometryType).OfType<string>()) });
        }

        return described;
    }

    // The admin list is the only one that names the layers of a service without a FeatureServer.
    private async Task<IReadOnlyList<CatalogLayer>> ListPublishedLayersAsync(CatalogService service, CancellationToken cancellationToken)
    {
        var layers = new List<PublishedLayerSummary>();
        if (service.LayerCount > 0 && !HoldsImagesOnly(service))
        {
            var unread = await CollectNamedAndOtherLayersAsync(service, layers, cancellationToken).ConfigureAwait(false);
            if (unread is not null)
            {
                throw unread;
            }
        }

        return [.. layers.Where(layer => layer.Enabled).Select(layer => BuildCatalogLayer(service, layer))];
    }

    private async Task<HonuaAdminOperationException?> CollectNamedAndOtherLayersAsync(
        CatalogService service,
        List<PublishedLayerSummary> layers,
        CancellationToken cancellationToken)
    {
        HonuaAdminOperationException? unread = null;
        if (service.ConnectionId is { Length: > 0 } named)
        {
            unread = await CollectPublishedLayersAsync(service, [named], layers, cancellationToken).ConfigureAwait(false);
            if (layers.Count >= service.LayerCount)
            {
                return null;
            }
        }

        var (active, inactive) = await LoadOtherConnectionsAsync(service.ConnectionId, cancellationToken).ConfigureAwait(false);
        unread = await CollectPublishedLayersAsync(service, active, layers, cancellationToken).ConfigureAwait(false) ?? unread;
        if (layers.Count < service.LayerCount && unread is null && inactive.Count > 0)
        {
            return new HonuaAdminOperationException(
                $"Layers of service '{service.Name}' are missing; inactive connection(s) skipped: {string.Join(", ", inactive)}.");
        }

        return layers.Count >= service.LayerCount ? null : unread;
    }

    private async Task<HonuaAdminOperationException?> CollectPublishedLayersAsync(
        CatalogService service,
        IReadOnlyList<string> connectionIds,
        List<PublishedLayerSummary> layers,
        CancellationToken cancellationToken)
    {
        HonuaAdminOperationException? unread = null;
        foreach (var connectionId in connectionIds)
        {
            try
            {
                layers.AddRange(await _published.ListLayersAsync(connectionId, service.Name, cancellationToken).ConfigureAwait(false));
            }
            catch (HonuaHttpException exception)
            {
                unread ??= new HonuaAdminOperationException(
                    $"Layers of service '{service.Name}' are missing, and connection '{connectionId}' cannot be read: {exception.Message}",
                    HonuaHttpFailure.FromException(exception));
            }

            if (layers.Count >= service.LayerCount)
            {
                return null;
            }
        }

        return unread;
    }

    // Images are counted as layers, but no connection lists them.
    private static bool HoldsImagesOnly(CatalogService service)
        => service.ServiceTypes.Count > 0 && service.ServiceTypes.All(type => RasterProtocols.Contains(type, StringComparer.OrdinalIgnoreCase));

    // The service names one connection, although its layers can be published on several.
    private async Task<(List<string> Active, List<string> Inactive)> LoadOtherConnectionsAsync(
        string? namedConnectionId, CancellationToken cancellationToken)
    {
        var active = new List<string>();
        var inactive = new List<string>();
        var connections = await _published.ListConnectionsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var connection in connections)
        {
            var id = connection.ConnectionId.ToString("D");
            if (string.Equals(id, namedConnectionId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            (connection.IsActive ? active : inactive).Add(id);
        }

        return (active, inactive);
    }

    private static CatalogLayer BuildCatalogLayer(CatalogService service, PublishedLayerSummary layer)
    {
        var layerId = layer.ServiceLayerIndex
            ?? throw new HonuaAdminOperationException(
                $"Layer '{layer.LayerName}' (storage id {layer.LayerId}) of service '{service.Name}' has no service layer index.");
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
