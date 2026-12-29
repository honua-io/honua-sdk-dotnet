// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry;

/// <summary>Transition kind emitted by <see cref="GeofenceMonitor"/>.</summary>
public enum GeofenceEventKind
{
    /// <summary>A tracked object entered the geofence boundary.</summary>
    Enter = 0,

    /// <summary>A tracked object exited the geofence boundary (beyond any configured hysteresis).</summary>
    Exit = 1,

    /// <summary>A tracked object remained inside the geofence for its configured dwell duration.</summary>
    Dwell = 2,
}

/// <summary>Zone definition registered with <see cref="GeofenceMonitor"/>.</summary>
public sealed record GeofenceZone
{
    /// <summary>Stable identifier for this geofence zone.</summary>
    public required string ZoneId { get; init; }

    /// <summary>Boundary geometry for this geofence zone.</summary>
    public required NtsGeometry Geometry { get; init; }

    /// <summary>Optional planar buffer distance applied to the boundary before evaluation.</summary>
    public double BufferDistance { get; init; }

    /// <summary>Optional planar hysteresis distance outside the boundary required before emitting exit.</summary>
    public double? HysteresisDistance { get; init; }

    /// <summary>Optional dwell duration threshold overriding the monitor default for this zone.</summary>
    public TimeSpan? DwellDuration { get; init; }

    /// <summary>Optional metadata copied onto emitted geofence events.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();

    /// <summary>Creates a <see cref="GeofenceZone"/> from a Well-Known Text geometry string.</summary>
    public static GeofenceZone FromWkt(string zoneId, string wkt, int srid = 4326)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(wkt);

        var geometry = GeometryText.ReadWkt(wkt);
        if (srid > 0)
        {
            geometry.SRID = srid;
        }

        return new GeofenceZone
        {
            ZoneId = zoneId,
            Geometry = geometry,
        };
    }

    /// <summary>Creates a <see cref="GeofenceZone"/> from a GeoJSON geometry string.</summary>
    public static GeofenceZone FromGeoJson(string zoneId, string geoJson, int srid = 4326)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(geoJson);

        var geometry = GeoJsonGeometryConverter.ReadGeometry(geoJson);
        if (srid > 0 && geometry.SRID <= 0)
        {
            geometry.SRID = srid;
        }

        return new GeofenceZone
        {
            ZoneId = zoneId,
            Geometry = geometry,
        };
    }

    /// <summary>Creates a <see cref="GeofenceZone"/> from an existing <see cref="HonuaGeofenceDefinition"/>.</summary>
    public static GeofenceZone FromDefinition(HonuaGeofenceDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new GeofenceZone
        {
            ZoneId = definition.GeofenceId,
            Geometry = definition.Geometry,
            BufferDistance = definition.BufferDistance,
            Metadata = definition.Metadata,
        };
    }
}

/// <summary>Configuration options for <see cref="GeofenceMonitor"/>.</summary>
public sealed record GeofenceMonitorOptions
{
    /// <summary>Default bounded channel capacity per <see cref="GeofenceMonitor.WatchEventsAsync(CancellationToken)"/> subscriber (1,024).</summary>
    public const int DefaultWatchChannelCapacity = 1024;

    /// <summary>Default planar exit hysteresis distance applied when a zone does not specify one.</summary>
    public double HysteresisDistance { get; init; }

    /// <summary>Default dwell threshold applied when a zone does not specify one.</summary>
    public TimeSpan? DwellDuration { get; init; }

    /// <summary>Optional timer interval for automatic background dwell checks.</summary>
    public TimeSpan? DwellCheckInterval { get; init; }

    /// <summary>Optional planar analysis and coordinate projection options.</summary>
    public PlanarGeometryAnalysisOptions? AnalysisOptions { get; init; }

    /// <summary>Optional clock and timer provider, defaulting to <see cref="System.TimeProvider.System"/>.</summary>
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Optional error handler invoked when a synchronous event subscriber throws an exception.</summary>
    public Action<Exception>? OnSubscriberError { get; init; }

    /// <summary>Bounded buffer capacity per <see cref="GeofenceMonitor.WatchEventsAsync(CancellationToken)"/> subscriber, defaulting to 1,024.</summary>
    public int WatchChannelCapacity { get; init; } = DefaultWatchChannelCapacity;
}

/// <summary>Enter, exit, or dwell event emitted by <see cref="GeofenceMonitor"/>.</summary>
public sealed record GeofenceEvent
{
    /// <summary>Identifier of the zone that emitted the event.</summary>
    public required string ZoneId { get; init; }

    /// <summary>Track or device identifier from the evaluated position, when supplied.</summary>
    public string? TrackId { get; init; }

    /// <summary>Transition kind (<see cref="GeofenceEventKind.Enter"/>, <see cref="GeofenceEventKind.Exit"/>, or <see cref="GeofenceEventKind.Dwell"/>).</summary>
    public required GeofenceEventKind Kind { get; init; }

    /// <summary>UTC timestamp at which the transition was evaluated.</summary>
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>Position associated with this transition.</summary>
    public required Point Location { get; init; }

    /// <summary>Planar distance from the active zone boundary, in the unit of the analysis CRS (zero while inside).</summary>
    public double Distance { get; init; }

    /// <summary>True when the analysis CRS is geographic, so that <see cref="Distance"/> is in degrees.</summary>
    public bool IsDistanceInDegrees { get; init; }

    /// <summary>Elapsed time spent inside the zone for dwell and exit events.</summary>
    public TimeSpan? DwellDuration { get; init; }

    /// <summary>Metadata copied from the triggering zone definition.</summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } = new Dictionary<string, string>();
}

/// <summary>Point-in-time state snapshot for a tracked object inside or outside a geofence zone.</summary>
public sealed record GeofenceZoneState
{
    /// <summary>Geofence zone identifier.</summary>
    public required string ZoneId { get; init; }

    /// <summary>Track or device identifier, when supplied.</summary>
    public string? TrackId { get; init; }

    /// <summary>Indicates whether the tracked object is currently inside the zone (including hysteresis).</summary>
    public bool IsInside { get; init; }

    /// <summary>UTC timestamp when the current inside visit began, if inside.</summary>
    public DateTimeOffset? EnteredAt { get; init; }

    /// <summary>Indicates whether a dwell event has already been emitted for the current visit.</summary>
    public bool DwellEmitted { get; init; }

    /// <summary>UTC timestamp of the most recent evaluation for this zone and track.</summary>
    public DateTimeOffset LastEvaluatedAt { get; init; }
}
