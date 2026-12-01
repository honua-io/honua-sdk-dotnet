// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Gets typed service metadata for the specified FeatureServer service.</summary>
    public async Task<FeatureServerServiceInfo> GetServiceInfoAsync(string serviceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        var url = $"{ServicePath(serviceId)}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerServiceInfo)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize service info.", body);
    }

    /// <summary>Gets typed layer or table metadata for the specified FeatureServer layer.</summary>
    public async Task<FeatureServerLayerInfo> GetLayerInfoAsync(string serviceId, int layerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        var url = $"{ServicePath(serviceId)}/{layerId}?f=json";

        var body = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerLayerInfo)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize layer info.", body);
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
        return JsonDocument.Parse(body);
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

        if (layer.HasAttachments)
        {
            capabilities.Add(FeatureCapabilities.Attachments);
        }

        if (advertised.Contains("Sync"))
        {
            capabilities.Add(FeatureCapabilities.Offline);
        }
    }

    private static SourceSchema BuildSourceSchema(FeatureServerLayerInfo layer)
    {
        var spatialReference = FormatSpatialReference(layer.SpatialReference);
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
            Nullable = field.Nullable,
            Length = field.Length,
            Editable = field.Editable,
            Required = !field.Nullable,
            DefaultValue = CloneJsonElement(field.DefaultValue),
            Domain = CloneJsonElement(field.Domain),
        };

    private static FeatureEditCapabilities BuildLayerEditCapabilities(FeatureServerLayerInfo layer)
    {
        var advertised = SplitCapabilities(layer.Capabilities);
        var hasAdvertised = advertised.Count > 0;
        var supportsAnyEdit = LayerSupportsEdits(advertised);

        return new FeatureEditCapabilities
        {
            SupportsAdds = supportsAnyEdit && (!hasAdvertised || advertised.Contains("Create") || advertised.Contains("Editing")),
            SupportsUpdates = supportsAnyEdit && (!hasAdvertised || advertised.Contains("Update") || advertised.Contains("Editing")),
            SupportsDeletes = supportsAnyEdit && (!hasAdvertised || advertised.Contains("Delete") || advertised.Contains("Editing")),
            SupportsRollbackOnFailure = supportsAnyEdit,
            NativeSurface = ProviderEditCapabilities.NativeSurface,
            UnsupportedReason = supportsAnyEdit ? null : "GeoServices FeatureServer layer does not advertise edit capabilities.",
        };
    }

    private static FeatureAttachmentCapabilities BuildLayerAttachmentCapabilities(FeatureServerLayerInfo layer)
    {
        return new FeatureAttachmentCapabilities
        {
            SupportsList = layer.HasAttachments,
            SupportsDownload = layer.HasAttachments,
            SupportsAdd = layer.HasAttachments,
            SupportsUpdate = layer.HasAttachments,
            SupportsDelete = layer.HasAttachments,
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
        => advertised.Count == 0 ||
           advertised.Contains("Create") ||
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
            Crs = FormatSpatialReference(extent.SpatialReference) ?? fallbackCrs,
        };
    }

    private static string? FormatSpatialReference(FeatureServerSpatialReference? spatialReference)
        => spatialReference?.Wkid > 0
            ? string.Create(CultureInfo.InvariantCulture, $"EPSG:{spatialReference.Wkid}")
            : null;

    private static JsonElement? CloneJsonElement(JsonElement? element)
        => element.HasValue ? element.Value.Clone() : null;

    private static string? JsonElementToRawText(JsonElement? element)
        => element.HasValue && element.Value.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null
            ? element.Value.GetRawText()
            : null;
}
