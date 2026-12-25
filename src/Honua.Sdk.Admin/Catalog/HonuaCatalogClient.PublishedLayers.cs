// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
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
        HonuaAdminOperationException? unread = null;
        await foreach (var connectionId in ConnectionsOfAsync(service, cancellationToken).ConfigureAwait(false))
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
                unread = null;
                break;
            }
        }

        return unread is null
            ? [.. layers.Where(layer => layer.Enabled).Select(layer => BuildCatalogLayer(service, layer))]
            : throw unread;
    }

    // Images are counted as layers, but no connection lists them.
    private static bool HoldsImagesOnly(CatalogService service)
        => service.ServiceTypes.Count > 0 && service.ServiceTypes.All(type => RasterProtocols.Contains(type, StringComparer.OrdinalIgnoreCase));

    // The service names one connection, although its layers can be published on several.
    private async IAsyncEnumerable<string> ConnectionsOfAsync(
        CatalogService service, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (service.LayerCount == 0 || HoldsImagesOnly(service))
        {
            yield break;
        }

        if (service.ConnectionId is { Length: > 0 } named)
        {
            yield return named;
        }

        var connections = await _published.ListConnectionsAsync(cancellationToken).ConfigureAwait(false);
        var others = connections
            .Where(connection => connection.IsActive)
            .Select(connection => connection.ConnectionId.ToString("D"))
            .Where(id => !string.Equals(id, service.ConnectionId, StringComparison.OrdinalIgnoreCase));
        foreach (var id in others)
        {
            yield return id;
        }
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
