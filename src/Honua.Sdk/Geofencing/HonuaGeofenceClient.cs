// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Geofencing;

/// <summary>Ergonomic geofencing facade combining <see cref="IHonuaAdminAlertsClient"/>, NTS geometries, fluent rules, and local <see cref="GeofenceMonitor"/> sync.</summary>
public sealed class HonuaGeofenceClient
{
    private const int DefaultSrid = 4326;
    private readonly IHonuaAdminAlertsClient _alertsClient;

    /// <summary>Initializes a new <see cref="HonuaGeofenceClient"/> over an admin alerts client.</summary>
    public HonuaGeofenceClient(IHonuaAdminAlertsClient alertsClient)
    {
        _alertsClient = alertsClient ?? throw new ArgumentNullException(nameof(alertsClient));
    }

    /// <summary>Creates a server alert zone from an NTS polygon/multipolygon or GeoJSON geometry.</summary>
    public Task<AlertZoneResponse> CreateZoneAsync(
        HonuaGeofenceZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _alertsClient.CreateAlertZoneAsync(request.ToAlertZoneRequest(), cancellationToken);
    }

    /// <summary>Updates a server alert zone from an NTS polygon/multipolygon or GeoJSON geometry.</summary>
    public Task<AlertZoneResponse> UpdateZoneAsync(
        long zoneId,
        HonuaGeofenceZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _alertsClient.UpdateAlertZoneAsync(zoneId, request.ToAlertZoneRequest(), cancellationToken);
    }

    /// <summary>Gets a single server alert zone by identifier.</summary>
    public Task<AlertZoneResponse> GetZoneAsync(long zoneId, CancellationToken cancellationToken = default)
        => _alertsClient.GetAlertZoneAsync(zoneId, cancellationToken);

    /// <summary>Lists server alert zones, optionally filtered by service identifier.</summary>
    public Task<IReadOnlyList<AlertZoneResponse>> ListZonesAsync(
        string? serviceId = null,
        CancellationToken cancellationToken = default)
        => _alertsClient.ListAlertZonesAsync(serviceId, cancellationToken);

    /// <summary>Deletes a server alert zone by identifier.</summary>
    public Task DeleteZoneAsync(long zoneId, CancellationToken cancellationToken = default)
        => _alertsClient.DeleteAlertZoneAsync(zoneId, cancellationToken);

    /// <summary>Creates a server alert rule built with <see cref="GeofenceRuleBuilder"/>.</summary>
    public Task<AlertRuleResponse> CreateRuleAsync(
        GeofenceRuleBuilder builder,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return _alertsClient.CreateAlertRuleAsync(builder.Build(), cancellationToken);
    }

    /// <summary>Updates a server alert rule built with <see cref="GeofenceRuleBuilder"/>.</summary>
    public Task<AlertRuleResponse> UpdateRuleAsync(
        long ruleId,
        GeofenceRuleBuilder builder,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return _alertsClient.UpdateAlertRuleAsync(ruleId, builder.Build(), cancellationToken);
    }

    /// <summary>Lists server alert rules, optionally filtered by service and layer identifiers.</summary>
    public Task<IReadOnlyList<AlertRuleResponse>> ListRulesAsync(
        string? serviceId = null,
        int? layerId = null,
        CancellationToken cancellationToken = default)
        => _alertsClient.ListAlertRulesAsync(serviceId, layerId, cancellationToken);

    /// <summary>Deletes a server alert rule by identifier.</summary>
    public Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken = default)
        => _alertsClient.DeleteAlertRuleAsync(ruleId, cancellationToken);

    /// <summary>Streams cursor-paginated trigger events recorded for an alert rule.</summary>
    public IAsyncEnumerable<AlertRuleRecentTriggerResponse> StreamRuleEventsAsync(
        long ruleId,
        AlertRuleEventsQuery? query = null,
        CancellationToken cancellationToken = default)
        => _alertsClient.StreamAlertRuleEventsAsync(
            new AlertRuleEventStreamRequest
            {
                RuleId = ruleId,
                Status = query?.Status,
                PageSize = query?.Limit,
                StartBefore = query?.Before,
            },
            cancellationToken);

    /// <summary>Streams cursor-paginated observability alert events matching an optional query.</summary>
    public IAsyncEnumerable<ObservabilityAlertEventResponse> StreamObservabilityAlertsAsync(
        ObservabilityAlertsQuery? query = null,
        CancellationToken cancellationToken = default)
        => _alertsClient.StreamObservabilityAlertsAsync(query, cancellationToken);

    /// <summary>Synchronizes active server alert zones into a local <see cref="GeofenceMonitor"/> for offline or edge evaluation.</summary>
    public async Task<IReadOnlyList<GeofenceZone>> SyncMonitorZonesAsync(
        GeofenceMonitor monitor,
        string? serviceId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        var serverZones = await _alertsClient.ListAlertZonesAsync(serviceId, cancellationToken).ConfigureAwait(false);
        var localZones = serverZones
            .Where(static zone => zone.IsActive && !string.IsNullOrWhiteSpace(zone.Wkt))
            .Select(ToGeofenceZone)
            .ToArray();

        monitor.ReplaceZones(localZones);
        return localZones;
    }

    /// <summary>Converts a server <see cref="AlertZoneResponse"/> with WKT geometry into a local <see cref="GeofenceZone"/>.</summary>
    public static GeofenceZone ToGeofenceZone(AlertZoneResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (string.IsNullOrWhiteSpace(response.Wkt))
        {
            throw new ArgumentException($"Alert zone {response.ZoneId} does not contain WKT geometry.", nameof(response));
        }

        var srid = response.Srid is > 0 ? response.Srid.Value : DefaultSrid;
        var geometry = GeometryText.ReadWkt(response.Wkt);
        geometry.SRID = srid;

        return new GeofenceZone
        {
            ZoneId = response.ZoneId.ToString(CultureInfo.InvariantCulture),
            Geometry = geometry,
            Metadata = BuildZoneMetadata(response),
        };
    }

    private static Dictionary<string, string> BuildZoneMetadata(AlertZoneResponse response)
    {
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        CopyNonNullMetadata(response.Metadata, metadata);

        if (!string.IsNullOrWhiteSpace(response.ZoneName))
        {
            metadata["zoneName"] = response.ZoneName;
        }

        if (!string.IsNullOrWhiteSpace(response.ServiceId))
        {
            metadata["serviceId"] = response.ServiceId;
        }

        return metadata;
    }

    private static void CopyNonNullMetadata(Dictionary<string, string?>? source, Dictionary<string, string> target)
    {
        if (source is null)
        {
            return;
        }

        foreach (var entry in source)
        {
            if (entry.Value is not null)
            {
                target[entry.Key] = entry.Value;
            }
        }
    }
}
