// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    private const int MaxDiscoveryFolders = 256;

    /// <summary>Lists folders and services published under the GeoServices REST services directory without requiring an admin key.</summary>
    public async Task<FeatureServerServiceDirectory> ListServicesAsync(string? folder = null, CancellationToken cancellationToken = default)
    {
        var path = ServicesDirectoryPath(folder);
        var body = await GetStringAsync($"{path}?f=json", cancellationToken).ConfigureAwait(false);
        return GeoServicesHttp.Json.Read(body, FeatureServerJsonContext.Default.FeatureServerServiceDirectory, "service directory");
    }

    /// <summary>Walks folders under the GeoServices REST services directory and returns discovered layers matching this client's service type.</summary>
    public async Task<IReadOnlyList<FeatureServerDiscoveredLayer>> ListLayersAsync(CancellationToken cancellationToken = default)
    {
        var layers = new List<FeatureServerDiscoveredLayer>();
        var pending = new Queue<string?>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        pending.Enqueue(null);
        visited.Add(string.Empty);

        while (pending.Count > 0)
        {
            var folder = pending.Dequeue();
            var directory = await ListServicesAsync(folder, cancellationToken).ConfigureAwait(false);
            EnqueueSubfolders(directory.Folders, folder, pending, visited);
            await CollectFolderLayersAsync(directory.Services, layers, cancellationToken).ConfigureAwait(false);
        }

        return layers;
    }

    private string ServicesDirectoryPath(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return _servicesPath;
        }

        var segments = folder.Split('/');
        if (!AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException("A folder path must use non-empty segments without '.' or '..'.", nameof(folder));
        }

        var escaped = string.Join('/', segments.Select(segment => Honua.Sdk.Abstractions.HonuaPathSegment.Escape(segment, nameof(folder))));
        return _servicesPath.Length == 0 ? escaped : $"{_servicesPath}/{escaped}";
    }

    private static void EnqueueSubfolders(
        IReadOnlyList<string>? folders,
        string? parent,
        Queue<string?> pending,
        HashSet<string> visited)
    {
        if (folders is null)
        {
            return;
        }

        foreach (var child in folders)
        {
            if (string.IsNullOrWhiteSpace(child) || !AreValidServiceIdSegments(child.Split('/')) || visited.Count >= MaxDiscoveryFolders)
            {
                continue;
            }

            var fullPath = string.IsNullOrEmpty(parent) ? child : $"{parent}/{child}";
            if (visited.Add(fullPath))
            {
                pending.Enqueue(fullPath);
            }
        }
    }

    private async Task CollectFolderLayersAsync(
        IReadOnlyList<FeatureServerServiceSummary>? services,
        List<FeatureServerDiscoveredLayer> target,
        CancellationToken cancellationToken)
    {
        if (services is null)
        {
            return;
        }

        foreach (var service in services)
        {
            if (!string.Equals(service.Type, _serviceTypeSegment, StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(service.Name))
            {
                continue;
            }

            var info = await GetServiceInfoAsync(service.Name, cancellationToken).ConfigureAwait(false);
            if (info.Layers is null)
            {
                continue;
            }

            foreach (var layer in info.Layers)
            {
                string? geometryType = null;
                if (layer.AdditionalProperties is not null &&
                    layer.AdditionalProperties.TryGetValue("geometryType", out var el) &&
                    el.ValueKind == JsonValueKind.String)
                {
                    geometryType = el.GetString();
                }

                target.Add(new FeatureServerDiscoveredLayer
                {
                    ServiceId = service.Name,
                    ServiceType = service.Type,
                    LayerId = layer.Id,
                    Name = layer.Name,
                    GeometryType = geometryType,
                });
            }
        }
    }

    /// <summary>Gets typed service metadata for the specified FeatureServer service.</summary>
    public async Task<FeatureServerServiceInfo> GetServiceInfoAsync(string serviceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        var url = $"{ServicePath(serviceId)}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return GeoServicesHttp.Json.Read(body, FeatureServerJsonContext.Default.FeatureServerServiceInfo, "service info");
    }

    /// <summary>Gets typed layer or table metadata for the specified FeatureServer layer.</summary>
    public async Task<FeatureServerLayerInfo> GetLayerInfoAsync(string serviceId, int layerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        var url = $"{ServicePath(serviceId)}/{layerId}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return GeoServicesHttp.Json.Read(body, FeatureServerJsonContext.Default.FeatureServerLayerInfo, "layer info");
    }

    /// <summary>Reads raw service metadata as a JSON document without projecting it into typed models.</summary>
    public Task<JsonDocument> GetServiceMetadataAsync(string serviceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        return GetMetadataDocumentAsync($"{ServicePath(serviceId)}?f=json", cancellationToken);
    }

    /// <summary>Reads raw layer metadata as a JSON document without projecting it into typed models.</summary>
    public Task<JsonDocument> GetLayerMetadataAsync(string serviceId, int layerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        return GetMetadataDocumentAsync($"{ServicePath(serviceId)}/{layerId}?f=json", cancellationToken);
    }

    /// <summary>Discovers capabilities and schema for a provider-neutral source descriptor.</summary>
    public async Task<SourceDescriptor> GetDescriptorAsync(SourceDescriptor descriptor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        var locator = descriptor.Locator;
        if (string.IsNullOrWhiteSpace(locator.ServiceId) || !locator.LayerId.HasValue)
        {
            throw new ArgumentException(
                "GeoServices descriptor discovery requires SourceDescriptor.Locator.ServiceId and LayerId.",
                nameof(descriptor));
        }

        var layer = await GetLayerInfoAsync(locator.ServiceId, locator.LayerId.Value, cancellationToken).ConfigureAwait(false);
        return descriptor with
        {
            Capabilities = BuildDiscoveredCapabilities(layer),
            Schema = BuildSourceSchema(layer),
        };
    }

    /// <summary>Gets effective edit capabilities advertised by the specified FeatureServer layer.</summary>
    public async Task<FeatureEditCapabilities> GetEditCapabilitiesAsync(
        string serviceId, int layerId, CancellationToken cancellationToken = default)
    {
        var layer = await GetLayerInfoAsync(serviceId, layerId, cancellationToken).ConfigureAwait(false);
        return BuildEditCapabilities(layer.Capabilities);
    }

    private async Task<JsonDocument> GetMetadataDocumentAsync(string url, CancellationToken cancellationToken)
    {
        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return GeoServicesHttp.Json.ReadDocument(body, "FeatureServer metadata response");
    }

    private static List<string> BuildDiscoveredCapabilities(FeatureServerLayerInfo layer)
    {
        var capabilities = new HashSet<string>(
            FeatureProtocolCapabilities.DefaultsFor(FeatureProtocolIds.GeoServicesFeatureService),
            StringComparer.Ordinal);
        var advertised = SplitCapabilities(layer.Capabilities);

        PruneUnsupportedQueryCapabilities(capabilities, layer, advertised);
        ApplyOptionalCapabilities(capabilities, layer, advertised);

        return FeatureCapabilities.All.Where(capabilities.Contains).ToList();
    }

    private static void PruneUnsupportedQueryCapabilities(
        HashSet<string> capabilities,
        FeatureServerLayerInfo layer,
        HashSet<string> advertised)
    {
        var hasAdvertised = advertised.Count > 0;
        if (hasAdvertised && !advertised.Contains("Query"))
        {
            capabilities.Remove(FeatureCapabilities.Query);
            capabilities.Remove(FeatureCapabilities.QueryAggregate);
            capabilities.Remove(FeatureCapabilities.QueryExtent);
            capabilities.Remove(FeatureCapabilities.QueryObjectIds);
            capabilities.Remove(FeatureCapabilities.TimeFilter);
            capabilities.Remove(FeatureCapabilities.SpatialRelationships);
            capabilities.Remove(FeatureCapabilities.Stream);
        }

        if (!layer.SupportsStatistics)
        {
            capabilities.Remove(FeatureCapabilities.QueryAggregate);
        }

        if (!layer.SupportsAdvancedQueries && hasAdvertised && !advertised.Contains("Query"))
        {
            capabilities.Remove(FeatureCapabilities.QueryExtent);
        }

        if (layer.TimeInfo is null)
        {
            capabilities.Remove(FeatureCapabilities.TimeFilter);
        }
    }

    private static void ApplyOptionalCapabilities(
        HashSet<string> capabilities,
        FeatureServerLayerInfo layer,
        HashSet<string> advertised)
    {
        if (!LayerSupportsEdits(advertised))
        {
            capabilities.Remove(FeatureCapabilities.ApplyEdits);
        }

        if (!layer.HasAttachments)
        {
            capabilities.Remove(FeatureCapabilities.Attachments);
        }

        if (layer.Relationships is not { ValueKind: JsonValueKind.Array } relationships || relationships.GetArrayLength() == 0)
        {
            capabilities.Remove(FeatureCapabilities.QueryRelated);
        }

        if (advertised.Contains("Sync"))
        {
            capabilities.Add(FeatureCapabilities.Offline);
        }
    }

    private static SourceSchema BuildSourceSchema(FeatureServerLayerInfo layer)
    {
        var spatialReference = HonuaSpatialReference.LabelFor(layer.SpatialReference?.Wkid);
        return new SourceSchema
        {
            Fields = layer.Fields?.Select(ToSourceField).ToList() ?? [],
            PrimaryKey = layer.ObjectIdField,
            ObjectIdField = layer.ObjectIdField,
            GlobalIdField = layer.GlobalIdField,
            GeometryType = ToSourceGeometryType(layer.GeometryType),
            Extent = ToFeatureBoundingBox(layer.Extent, spatialReference),
            SpatialReference = spatialReference,
            TimeField = layer.TimeInfo?.StartTimeField,
            TimeInfo = BuildSourceTimeInfo(layer.TimeInfo),
            EditCapabilities = BuildLayerEditCapabilities(layer),
            AttachmentCapabilities = BuildLayerAttachmentCapabilities(layer),
        };
    }

    private static SourceTimeInfo? BuildSourceTimeInfo(FeatureServerTimeInfo? timeInfo)
        => timeInfo is null
            ? null
            : new SourceTimeInfo
            {
                StartTimeField = timeInfo.StartTimeField,
                EndTimeField = timeInfo.EndTimeField,
                TrackIdField = timeInfo.TrackIdField,
                TimeReference = JsonElementToRawText(timeInfo.TimeReference),
            };

    private static SourceField ToSourceField(FeatureServerField field)
        => new()
        {
            Name = field.Name,
            Alias = field.Alias,
            Type = field.Type,
            Nullable = field.IsNullable,
            Length = field.Length,
            Editable = field.IsEditable,
            Required = field.IsNullable is false,
            DefaultValue = CloneJsonElement(field.DefaultValue),
            Domain = CloneJsonElement(field.Domain),
        };

    private static FeatureEditCapabilities BuildLayerEditCapabilities(FeatureServerLayerInfo layer)
    {
        var advertised = SplitCapabilities(layer.Capabilities);
        var supportsAnyEdit = LayerSupportsEdits(advertised);
        var supportsEveryEdit = advertised.Contains("Editing");

        return new FeatureEditCapabilities
        {
            SupportsAdds = supportsEveryEdit || advertised.Contains("Create"),
            SupportsUpdates = supportsEveryEdit || advertised.Contains("Update"),
            SupportsDeletes = supportsEveryEdit || advertised.Contains("Delete"),
            SupportsRollbackOnFailure = supportsAnyEdit,
            SupportsVersionedEditSessions = supportsAnyEdit && layer.IsDataBranchVersioned is true,
            NativeSurface = ProviderEditCapabilities.NativeSurface,
            UnsupportedReason = supportsAnyEdit ? null : "GeoServices FeatureServer layer does not advertise edit capabilities.",
        };
    }

    private static FeatureAttachmentCapabilities BuildLayerAttachmentCapabilities(FeatureServerLayerInfo layer)
    {
        var edits = BuildLayerEditCapabilities(layer);
        return new FeatureAttachmentCapabilities
        {
            SupportsList = layer.HasAttachments,
            SupportsDownload = layer.HasAttachments,
            SupportsAdd = layer.HasAttachments && edits.SupportsAdds,
            SupportsUpdate = layer.HasAttachments && edits.SupportsUpdates,
            SupportsDelete = layer.HasAttachments && edits.SupportsDeletes,
            NativeSurface = ProviderAttachmentCapabilities.NativeSurface,
            UnsupportedReason = layer.HasAttachments
                ? null
                : "GeoServices FeatureServer layer does not advertise attachment support.",
        };
    }

    private static FeatureEditCapabilities BuildEditCapabilities(string? capabilities)
    {
        var tokens = SplitCapabilities(capabilities);
        var supportsAdds = tokens.Contains("Create") || tokens.Contains("Editing");
        var supportsUpdates = tokens.Contains("Update") || tokens.Contains("Editing");
        var supportsDeletes = tokens.Contains("Delete") || tokens.Contains("Editing");

        return new FeatureEditCapabilities
        {
            SupportsAdds = supportsAdds,
            SupportsUpdates = supportsUpdates,
            SupportsDeletes = supportsDeletes,
            SupportsRollbackOnFailure = supportsAdds || supportsUpdates || supportsDeletes,
            NativeSurface = "GeoServices FeatureServer applyEdits"
        };
    }

    private static bool LayerSupportsEdits(HashSet<string> advertised)
        => advertised.Contains("Create") ||
           advertised.Contains("Update") ||
           advertised.Contains("Delete") ||
           advertised.Contains("Editing");

    private static HashSet<string> SplitCapabilities(string? capabilities)
        => string.IsNullOrWhiteSpace(capabilities)
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : capabilities
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static FeatureSpatialGeometryType ToSourceGeometryType(string? geometryType)
        => geometryType switch
        {
            "esriGeometryPoint" => FeatureSpatialGeometryType.Point,
            "esriGeometryEnvelope" => FeatureSpatialGeometryType.Envelope,
            "esriGeometryMultipoint" => FeatureSpatialGeometryType.MultiPoint,
            "esriGeometryPolyline" => FeatureSpatialGeometryType.Polyline,
            "esriGeometryPolygon" => FeatureSpatialGeometryType.Polygon,
            _ => FeatureSpatialGeometryType.Unspecified,
        };

    private static FeatureBoundingBox? ToFeatureBoundingBox(FeatureServerExtent? extent, string? fallbackCrs)
    {
        if (extent is null)
        {
            return null;
        }

        return new FeatureBoundingBox
        {
            MinX = extent.Xmin,
            MinY = extent.Ymin,
            MaxX = extent.Xmax,
            MaxY = extent.Ymax,
            Crs = HonuaSpatialReference.LabelFor(extent.SpatialReference?.Wkid) ?? fallbackCrs,
        };
    }

    private static JsonElement? CloneJsonElement(JsonElement? element)
        => element.HasValue ? element.Value.Clone() : null;

    private static string? JsonElementToRawText(JsonElement? element)
        => element.HasValue && element.Value.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null
            ? element.Value.GetRawText()
            : null;
}
