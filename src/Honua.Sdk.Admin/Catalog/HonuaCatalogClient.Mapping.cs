// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.ObjectModel;
using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Catalog;

public sealed partial class HonuaCatalogClient
{
    private static CatalogService BuildCatalogService(
        ServiceSummary summary,
        CatalogFeatureServerServiceInfo? serviceInfo,
        MetadataResource? metadata)
    {
        var serviceTypes = NormalizeValues(summary.EnabledProtocols);
        var capabilities = MergeValues(serviceTypes, SplitCsv(serviceInfo?.Capabilities));
        var tags = GetTags(metadata);
        var owner = GetOwner(metadata);

        return new CatalogService
        {
            Id = summary.ServiceName,
            Name = summary.ServiceName,
            Description = FirstNonWhiteSpace(
                summary.Description,
                serviceInfo?.ServiceDescription,
                GetSpecString(metadata?.Spec, "description", "title")),
            LayerCount = summary.LayerCount,
            ServiceTypes = serviceTypes,
            Capabilities = capabilities,
            GeometryTypes = [],
            Extent = ToBoundingBox(serviceInfo?.FullExtent ?? serviceInfo?.InitialExtent),
            Namespace = metadata?.Metadata?.Namespace,
            Owner = owner,
            Tags = tags,
            MetadataResource = metadata
        };
    }

    private static CatalogLayer BuildCatalogLayer(
        CatalogService service,
        CatalogFeatureServerLayerInfo layer,
        CatalogMetadataIndex metadata)
    {
        var layerName = FirstNonWhiteSpace(layer.Name, layer.Id.ToString(CultureInfo.InvariantCulture))!;
        var layerMetadata = metadata.FindLayer(service.Name, layer.Id, layerName);
        var geometryType = NormalizeGeometryType(layer.GeometryType ?? GetSpecString(layerMetadata?.Spec, "geometryType"));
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
                SpatialReference = ToSpatialReference(layer.SpatialReference ?? layer.Extent?.SpatialReference),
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
            Description = FirstNonWhiteSpace(layer.Description, GetSpecString(layerMetadata?.Spec, "description", "title")),
            ServiceTypes = service.ServiceTypes,
            Capabilities = capabilities,
            GeometryType = geometryType,
            Extent = ToBoundingBox(layer.Extent),
            SourceDescriptor = source,
            Namespace = layerMetadata?.Metadata?.Namespace,
            Owner = GetOwner(layerMetadata),
            Tags = GetTags(layerMetadata),
            MetadataResource = layerMetadata
        };
    }

    private static ReadOnlyCollection<CatalogGroup> BuildGroups(IReadOnlyList<MetadataResource> resources)
        => resources.Select(BuildGroup).ToList().AsReadOnly();

    private static CatalogGroup BuildGroup(MetadataResource resource)
    {
        var name = GetResourceName(resource);
        return new CatalogGroup
        {
            Id = GetResourceId(resource),
            Name = name,
            Namespace = resource.Metadata?.Namespace,
            Description = GetSpecString(resource.Spec, "description", "title"),
            Owner = GetOwner(resource),
            Tags = GetTags(resource),
            Resource = resource
        };
    }

    private static ReadOnlyCollection<CatalogSourceDescriptor> BuildSourceDescriptors(IReadOnlyList<MetadataResource> resources)
        => resources
            .Select(TryBuildSourceDescriptor)
            .Where(static descriptor => descriptor is not null)
            .Select(static descriptor => descriptor!)
            .ToList()
            .AsReadOnly();

    private static CatalogSourceDescriptor? TryBuildSourceDescriptor(MetadataResource resource)
    {
        if (!TryReadSourceDescriptor(resource.Spec, out var descriptor))
        {
            return null;
        }

        return new CatalogSourceDescriptor
        {
            Id = GetResourceId(resource),
            Name = GetResourceName(resource),
            Namespace = resource.Metadata?.Namespace,
            Owner = GetOwner(resource),
            Tags = GetTags(resource),
            Descriptor = descriptor,
            Resource = resource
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
            Namespace = service.Namespace,
            Owner = service.Owner,
            Tags = service.Tags,
            ServiceTypes = service.ServiceTypes,
            Capabilities = service.Capabilities,
            Extent = service.Extent,
            CreatedAt = service.MetadataResource?.Metadata?.CreatedAt,
            UpdatedAt = service.MetadataResource?.Metadata?.UpdatedAt,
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
            Namespace = layer.Namespace,
            Owner = layer.Owner,
            Tags = layer.Tags,
            ServiceTypes = layer.ServiceTypes,
            Capabilities = layer.Capabilities,
            GeometryType = layer.GeometryType,
            Extent = layer.Extent,
            CreatedAt = layer.MetadataResource?.Metadata?.CreatedAt,
            UpdatedAt = layer.MetadataResource?.Metadata?.UpdatedAt,
            Layer = layer
        };

    private static CatalogItem ToItem(CatalogGroup group)
        => new()
        {
            Id = group.Id,
            Kind = CatalogItemKind.Group,
            Name = group.Name,
            Description = group.Description,
            Namespace = group.Namespace,
            Owner = group.Owner,
            Tags = group.Tags,
            CreatedAt = group.Resource.Metadata?.CreatedAt,
            UpdatedAt = group.Resource.Metadata?.UpdatedAt,
            Group = group
        };

    private static CatalogItem ToItem(CatalogSourceDescriptor descriptor)
        => new()
        {
            Id = descriptor.Id,
            Kind = CatalogItemKind.SourceDescriptor,
            Name = descriptor.Name,
            Namespace = descriptor.Namespace,
            Owner = descriptor.Owner,
            Tags = descriptor.Tags,
            ServiceTypes = [descriptor.Descriptor.Protocol],
            Capabilities = descriptor.Descriptor.Capabilities,
            GeometryType = descriptor.Descriptor.Schema?.GeometryType.ToString(),
            Extent = descriptor.Descriptor.Schema?.Extent,
            CreatedAt = descriptor.Resource.Metadata?.CreatedAt,
            UpdatedAt = descriptor.Resource.Metadata?.UpdatedAt,
            SourceDescriptor = descriptor
        };
}
