// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Threading.Channels;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry;

internal static class GeofenceMonitorSupport
{
    internal static GeofenceMonitorOptions ValidateOptions(GeofenceMonitorOptions options)
    {
        HonuaGeofenceEvaluator.EnsureFinite(options.HysteresisDistance, nameof(options.HysteresisDistance));
        ArgumentOutOfRangeException.ThrowIfNegative(options.HysteresisDistance);
        if (options.DwellDuration is { } dwell && dwell < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "DwellDuration must be non-negative.");
        }

        if (options.DwellCheckInterval is { } interval && interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "DwellCheckInterval must be positive.");
        }

        return options;
    }

    internal static PreparedGeofenceZone PrepareZone(GeofenceZone zone, GeofenceMonitorOptions options)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentException.ThrowIfNullOrWhiteSpace(zone.ZoneId);
        ArgumentNullException.ThrowIfNull(zone.Geometry);
        HonuaGeofenceEvaluator.EnsureNotEmpty(zone.Geometry, nameof(zone.Geometry));
        HonuaGeofenceEvaluator.EnsureFinite(zone.BufferDistance, nameof(zone.BufferDistance));
        ArgumentOutOfRangeException.ThrowIfNegative(zone.BufferDistance);

        var hysteresis = ResolveHysteresis(zone, options);
        var dwell = ResolveDwell(zone, options);
        var activeGeometry = BuildActiveGeometry(zone, options, hysteresis);
        var preparedExit = BuildExitGeometry(activeGeometry, hysteresis);

        return new PreparedGeofenceZone
        {
            ZoneId = zone.ZoneId,
            ActiveGeometry = activeGeometry,
            PreparedActiveGeometry = PreparedGeometryFactory.Prepare(activeGeometry),
            PreparedExitGeometry = preparedExit,
            DwellDuration = dwell,
            Metadata = new Dictionary<string, string>(zone.Metadata, StringComparer.Ordinal),
        };
    }

    internal static Point PreparePosition(Point location, PlanarGeometryAnalysisOptions? analysisOptions)
    {
        HonuaGeofenceEvaluator.EnsureNotEmpty(location, nameof(location));
        var projected = HonuaGeofenceEvaluator.ProjectForAnalysis(location, analysisOptions);
        return projected as Point
            ?? throw new InvalidOperationException("Projected geofence position did not remain a point geometry.");
    }

    internal static GeofenceEvent? EvaluateInsideState(
        PreparedGeofenceZone zone,
        EvaluatedGeofenceSample sample,
        MutableTrackState state)
    {
        var retentionGeometry = zone.PreparedExitGeometry ?? zone.PreparedActiveGeometry;
        if (retentionGeometry.Covers(sample.ProjectedPoint))
        {
            state.LastEvaluatedAt = sample.Timestamp;
            state.LastLocation = sample.OriginalLocation;
            return TryCreateDwellEvent(zone, sample.TrackId, new GeofenceDwellCheck(state, sample.Timestamp));
        }

        var elapsed = ClampNonNegative(sample.Timestamp - state.EnteredAt!.Value);
        var distance = zone.ActiveGeometry.Distance(sample.ProjectedPoint);
        state.IsInside = false;
        state.EnteredAt = null;
        state.DwellEmitted = false;
        state.LastEvaluatedAt = sample.Timestamp;
        state.LastLocation = sample.OriginalLocation;
        return BuildEvent(zone, sample, new GeofenceEventTransition(GeofenceEventKind.Exit, distance, elapsed));
    }

    internal static GeofenceEvent? TryCreateDwellEvent(
        PreparedGeofenceZone zone,
        string? trackId,
        GeofenceDwellCheck check)
    {
        if (check.State.DwellEmitted || zone.DwellDuration is not { } threshold || check.State.EnteredAt is not { } enteredAt)
        {
            return null;
        }

        var elapsed = check.AsOf - enteredAt;
        if (elapsed < threshold)
        {
            return null;
        }

        check.State.DwellEmitted = true;
        return new GeofenceEvent
        {
            ZoneId = zone.ZoneId,
            TrackId = trackId,
            Kind = GeofenceEventKind.Dwell,
            Timestamp = check.AsOf,
            Location = check.State.LastLocation,
            Distance = 0,
            DwellDuration = elapsed,
            Metadata = zone.Metadata,
        };
    }

    internal static GeofenceEvent BuildEvent(
        PreparedGeofenceZone zone,
        EvaluatedGeofenceSample sample,
        GeofenceEventTransition transition) => new()
    {
        ZoneId = zone.ZoneId,
        TrackId = sample.TrackId,
        Kind = transition.Kind,
        Timestamp = sample.Timestamp,
        Location = sample.OriginalLocation,
        Distance = transition.Distance,
        DwellDuration = transition.DwellDuration,
        Metadata = zone.Metadata,
    };

    internal static void Dispatch(GeofenceDispatchBatch batch)
    {
        foreach (var ev in batch.Events)
        {
            foreach (var channel in batch.Channels)
            {
                channel.Writer.TryWrite(ev);
            }

            foreach (var callback in batch.Callbacks)
            {
                callback(ev);
            }
        }
    }

    internal static TimeSpan ClampNonNegative(TimeSpan value) => value < TimeSpan.Zero ? TimeSpan.Zero : value;

    private static double ResolveHysteresis(GeofenceZone zone, GeofenceMonitorOptions options)
    {
        var hysteresis = zone.HysteresisDistance ?? options.HysteresisDistance;
        HonuaGeofenceEvaluator.EnsureFinite(hysteresis, nameof(zone.HysteresisDistance));
        ArgumentOutOfRangeException.ThrowIfNegative(hysteresis);
        return hysteresis;
    }

    private static TimeSpan? ResolveDwell(GeofenceZone zone, GeofenceMonitorOptions options)
    {
        var dwell = zone.DwellDuration ?? options.DwellDuration;
        if (dwell is { } dwellValue && dwellValue < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(zone), "DwellDuration must be non-negative.");
        }

        return dwell;
    }

    private static NtsGeometry BuildActiveGeometry(
        GeofenceZone zone,
        GeofenceMonitorOptions options,
        double hysteresis)
    {
        var active = HonuaGeofenceEvaluator.ProjectForAnalysis(zone.Geometry, options.AnalysisOptions);
        if (zone.BufferDistance > 0 || hysteresis > 0)
        {
            HonuaGeofenceEvaluator.EnsurePlanarMeasurementAllowed(active, options.AnalysisOptions);
        }

        if (zone.BufferDistance <= 0)
        {
            return active;
        }

        var buffered = active.Buffer(zone.BufferDistance);
        HonuaGeofenceEvaluator.EnsureNotEmpty(buffered, nameof(zone.Geometry));
        return buffered;
    }

    private static IPreparedGeometry? BuildExitGeometry(NtsGeometry activeGeometry, double hysteresis)
    {
        if (hysteresis <= 0)
        {
            return null;
        }

        var exitGeometry = activeGeometry.Buffer(hysteresis);
        HonuaGeofenceEvaluator.EnsureNotEmpty(exitGeometry, nameof(activeGeometry));
        return PreparedGeometryFactory.Prepare(exitGeometry);
    }
}

internal sealed class PreparedGeofenceZone
{
    public required string ZoneId { get; init; }
    public required NtsGeometry ActiveGeometry { get; init; }
    public required IPreparedGeometry PreparedActiveGeometry { get; init; }
    public IPreparedGeometry? PreparedExitGeometry { get; init; }
    public TimeSpan? DwellDuration { get; init; }
    public required IReadOnlyDictionary<string, string> Metadata { get; init; }
}

internal sealed class MutableTrackState
{
    public bool IsInside { get; set; }
    public DateTimeOffset? EnteredAt { get; set; }
    public bool DwellEmitted { get; set; }
    public DateTimeOffset LastEvaluatedAt { get; set; }
    public required Point LastLocation { get; set; }
}

internal sealed class EvaluatedGeofenceSample
{
    public required Point ProjectedPoint { get; init; }
    public required Point OriginalLocation { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public string? TrackId { get; init; }
}

internal readonly record struct TrackZoneKey(string ZoneId, string TrackId);
internal readonly record struct GeofenceEventTransition(GeofenceEventKind Kind, double Distance, TimeSpan? DwellDuration);
internal readonly record struct GeofenceDwellCheck(MutableTrackState State, DateTimeOffset AsOf);

internal readonly record struct GeofenceDispatchBatch(
    IReadOnlyList<GeofenceEvent> Events,
    Action<GeofenceEvent>[] Callbacks,
    Channel<GeofenceEvent>[] Channels)
{
    public static readonly GeofenceDispatchBatch Empty = new([], [], []);
}
