// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private static CatalogService BuildCatalogService(
        ServiceSummary summary,
        CatalogFeatureServerServiceInfo? serviceInfo)
    {
        var serviceTypes = NormalizeValues(summary.EnabledProtocols);
        var capabilities = MergeValues(serviceTypes, SplitCsv(serviceInfo?.Capabilities));

        return new CatalogService
        {
            Id = summary.ServiceName,
            Name = summary.ServiceName,
            Description = FirstNonWhiteSpace(summary.Description, serviceInfo?.ServiceDescription),
            LayerCount = summary.LayerCount,
            ServiceTypes = serviceTypes,
            Capabilities = capabilities,
            GeometryTypes = NormalizeValues(serviceInfo?.Layers?.Select(layer => NormalizeGeometryType(layer.GeometryType)).OfType<string>()),
            ConnectionId = summary.ConnectionId,
            Extent = ToBoundingBox(serviceInfo?.FullExtent ?? serviceInfo?.InitialExtent)
        };
    }

    private static CatalogLayer BuildCatalogLayer(
        CatalogService service,
        CatalogFeatureServerLayerInfo layer)
    {
        var layerName = FirstNonWhiteSpace(layer.Name, layer.Id.ToString(CultureInfo.InvariantCulture))!;
        var geometryType = NormalizeGeometryType(layer.GeometryType);
        var capabilities = MergeValues(
            service.ServiceTypes,
            SplitCsv(layer.Capabilities),
            layer.SupportsStatistics ? ["Statistics"] : [],
            layer.HasAttachments ? ["Attachments"] : []);
        var source = new SourceDescriptor
        {
            Id = $"{service.Name}/{layer.Id}",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator
            {
                Url = $"/rest/services/{HonuaPathSegment.Escape(service.Name, nameof(service.Name))}/FeatureServer/{layer.Id}",
                ServiceId = service.Name,
                LayerId = layer.Id
            },
            Capabilities = capabilities,
            Schema = new SourceSchema
            {
                GeometryType = ToFeatureGeometryType(geometryType),
                Extent = ToBoundingBox(layer.Extent),
                SpatialReference = ToCrsLabel(layer.SpatialReference ?? layer.Extent?.SpatialReference),
                ObjectIdField = layer.ObjectIdField,
                GlobalIdField = layer.GlobalIdField
            }
        };

        return new CatalogLayer
        {
            Id = source.Id,
            ServiceName = service.Name,
            LayerId = layer.Id,
            Name = layerName,
            Description = FirstNonWhiteSpace(layer.Description),
            ServiceTypes = service.ServiceTypes,
            Capabilities = capabilities,
            GeometryType = geometryType,
            Extent = ToBoundingBox(layer.Extent),
            SourceDescriptor = source
        };
    }

    private static CatalogItem ToItem(CatalogService service)
        => new()
        {
            Id = service.Id,
            Kind = CatalogItemKind.Service,
            Name = service.Name,
            Description = service.Description,
            ServiceName = service.Name,
            ServiceTypes = service.ServiceTypes,
            Capabilities = service.Capabilities,
            GeometryType = service.GeometryTypes is [var only] ? only : null,
            Extent = service.Extent,
            Service = service
        };

    private static CatalogItem ToItem(CatalogLayer layer)
        => new()
        {
            Id = layer.Id,
            Kind = CatalogItemKind.Layer,
            Name = layer.Name,
            Description = layer.Description,
            ServiceName = layer.ServiceName,
            LayerId = layer.LayerId,
            ServiceTypes = layer.ServiceTypes,
            Capabilities = layer.Capabilities,
            GeometryType = layer.GeometryType,
            Extent = layer.Extent,
            Layer = layer
        };
}
