// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Honua.Sdk.Geometry;

/// <summary>Thread-safe, NativeAOT-safe local geofence monitor emitting enter, exit, and dwell events with hysteresis and dwell timers.</summary>
public sealed class GeofenceMonitor : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, PreparedGeofenceZone> _zones = new(StringComparer.Ordinal);
    private readonly Dictionary<TrackZoneKey, MutableTrackState> _states = new();
    private readonly Dictionary<long, Action<GeofenceEvent>> _callbacks = new();
    private readonly Dictionary<long, Channel<GeofenceEvent>> _channels = new();
    private readonly GeofenceMonitorOptions _options;
    private readonly GeofenceEventDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly ITimer? _dwellTimer;
    private long _nextSubscriptionId;
    private bool _disposed;

    /// <summary>Initializes an empty <see cref="GeofenceMonitor"/> with optional hysteresis, dwell, and projection settings.</summary>
    public GeofenceMonitor(GeofenceMonitorOptions? options = null)
    {
        _options = GeofenceMonitorSupport.ValidateOptions(options ?? new GeofenceMonitorOptions());
        _dispatcher = new GeofenceEventDispatcher(_options.OnSubscriberError);
        _timeProvider = _options.TimeProvider ?? TimeProvider.System;
        if (_options.DwellCheckInterval is { } interval)
        {
            _dwellTimer = _timeProvider.CreateTimer(OnDwellTimerTick, null, interval, interval);
        }
    }

    /// <summary>Initializes a <see cref="GeofenceMonitor"/> preloaded with the supplied geofence zones.</summary>
    public GeofenceMonitor(IEnumerable<GeofenceZone> zones, GeofenceMonitorOptions? options = null)
        : this(options)
    {
        ArgumentNullException.ThrowIfNull(zones);
        ReplaceZones(zones);
    }

    /// <summary>Gets a snapshot of the currently registered geofence zone identifiers.</summary>
    public IReadOnlyList<string> ZoneIds
    {
        get
        {
            lock (_gate)
            {
                return _zones.Keys.ToArray();
            }
        }
    }

    /// <summary>Registers or updates a geofence zone using prepared NTS geometries.</summary>
    public void AddOrUpdateZone(GeofenceZone zone)
    {
        var prepared = GeofenceMonitorSupport.PrepareZone(zone, _options);
        lock (_gate)
        {
            ThrowIfDisposed();
            _zones[prepared.ZoneId] = prepared;
        }
    }

    /// <summary>Registers or updates a geofence zone converted from a <see cref="HonuaGeofenceDefinition"/>.</summary>
    public void AddOrUpdateZone(HonuaGeofenceDefinition definition)
        => AddOrUpdateZone(GeofenceZone.FromDefinition(definition));

    /// <summary>Atomically replaces all registered zones while preserving state for retained zone identifiers.</summary>
    public void ReplaceZones(IEnumerable<GeofenceZone> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var prepared = new Dictionary<string, PreparedGeofenceZone>(StringComparer.Ordinal);
        foreach (var entry in zones.Select(zone => GeofenceMonitorSupport.PrepareZone(zone, _options)))
        {
            prepared[entry.ZoneId] = entry;
        }

        lock (_gate)
        {
            ThrowIfDisposed();
            _zones.Clear();
            foreach (var entry in prepared)
            {
                _zones[entry.Key] = entry.Value;
            }

            PruneRemovedZoneStatesLocked();
        }
    }

    /// <summary>Removes a registered geofence zone and clears its tracked state.</summary>
    public bool RemoveZone(string zoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        lock (_gate)
        {
            ThrowIfDisposed();
            if (!_zones.Remove(zoneId))
            {
                return false;
            }

            PruneRemovedZoneStatesLocked();
            return true;
        }
    }

    /// <summary>Returns a point-in-time snapshot of all tracked zone/track states.</summary>
    public IReadOnlyList<GeofenceZoneState> GetStates()
    {
        lock (_gate)
        {
            return _states.Select(static pair => new GeofenceZoneState
            {
                ZoneId = pair.Key.ZoneId,
                TrackId = string.IsNullOrEmpty(pair.Key.TrackId) ? null : pair.Key.TrackId,
                IsInside = pair.Value.IsInside,
                EnteredAt = pair.Value.EnteredAt,
                DwellEmitted = pair.Value.DwellEmitted,
                LastEvaluatedAt = pair.Value.LastSample.Timestamp,
            }).ToArray();
        }
    }

    /// <summary>Clears tracked transition and dwell state for a single track identifier.</summary>
    public void ResetTrack(string trackId)
    {
        ArgumentNullException.ThrowIfNull(trackId);
        lock (_gate)
        {
            var keys = _states.Keys.Where(k => string.Equals(k.TrackId, trackId, StringComparison.Ordinal)).ToArray();
            foreach (var key in keys)
            {
                _states.Remove(key);
            }
        }
    }

    /// <summary>Clears all tracked transition and dwell state while keeping registered zones.</summary>
    public void ClearState()
    {
        lock (_gate)
        {
            _states.Clear();
        }
    }

    /// <summary>Evaluates a position sample across all registered zones and emits enter, exit, or dwell transitions.</summary>
    public IReadOnlyList<GeofenceEvent> ProcessPosition(HonuaGeofencePosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(position.Location);

        var projected = GeofenceMonitorSupport.PreparePosition(position.Location, _options.AnalysisOptions);
        var sample = new EvaluatedGeofenceSample
        {
            ProjectedPoint = projected,
            IsInDegrees = AnalysisProjection.IsMeasuredInDegrees(projected, _options.AnalysisOptions),
            OriginalLocation = position.Location,
            Timestamp = position.Timestamp ?? _timeProvider.GetUtcNow(),
            TrackId = position.TrackId,
        };

        GeofenceDispatchBatch batch;
        lock (_gate)
        {
            ThrowIfDisposed();
            batch = EvaluateSampleLocked(sample);
            if (!_dispatcher.EnqueueLocked(batch))
            {
                return batch.Events;
            }
        }

        _dispatcher.Drain(_gate);
        return batch.Events;
    }

    /// <summary>Checks active inside visits against their dwell thresholds and emits any due dwell events.</summary>
    public IReadOnlyList<GeofenceEvent> EvaluateDwellTimers(DateTimeOffset? asOf = null)
    {
        var now = asOf ?? _timeProvider.GetUtcNow();
        GeofenceDispatchBatch batch;
        lock (_gate)
        {
            if (_disposed)
            {
                return [];
            }

            batch = EvaluateDwellTimersLocked(now);
            if (!_dispatcher.EnqueueLocked(batch))
            {
                return batch.Events;
            }
        }

        _dispatcher.Drain(_gate);
        return batch.Events;
    }

    /// <summary>Processes an asynchronous stream of positions and yields every emitted geofence transition event.</summary>
    public async IAsyncEnumerable<GeofenceEvent> ProcessStreamAsync(
        IAsyncEnumerable<HonuaGeofencePosition> positions,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(positions);

        await foreach (var position in positions.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            foreach (var ev in ProcessPosition(position))
            {
                yield return ev;
            }
        }
    }

    /// <summary>Registers a synchronous callback invoked whenever this monitor emits a geofence event.</summary>
    public IDisposable Subscribe(Action<GeofenceEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        long id;
        lock (_gate)
        {
            ThrowIfDisposed();
            id = ++_nextSubscriptionId;
            _callbacks[id] = handler;
        }

        return new CallbackUnsubscriber(this, id);
    }

    /// <summary>Streams geofence events asynchronously using the monitor's bounded channel capacity.</summary>
    public IAsyncEnumerable<GeofenceEvent> WatchEventsAsync(
        CancellationToken cancellationToken = default)
        => WatchEventsCoreAsync(_options.WatchChannelCapacity, cancellationToken);

    /// <summary>Streams geofence events asynchronously with an explicit bounded channel capacity that drops oldest items on overflow.</summary>
    public IAsyncEnumerable<GeofenceEvent> WatchEventsAsync(
        int capacity,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        return WatchEventsCoreAsync(capacity, cancellationToken);
    }

    private async IAsyncEnumerable<GeofenceEvent> WatchEventsCoreAsync(
        int capacity,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<GeofenceEvent>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });
        long id;
        lock (_gate)
        {
            ThrowIfDisposed();
            id = ++_nextSubscriptionId;
            _channels[id] = channel;
        }

        try
        {
            await foreach (var ev in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return ev;
            }
        }
        finally
        {
            lock (_gate)
            {
                _channels.Remove(id);
            }
        }
    }

    /// <summary>Stops any automatic dwell timer and completes all active event streams.</summary>
    public void Dispose()
    {
        Channel<GeofenceEvent>[] channelsToComplete;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            channelsToComplete = _channels.Values.ToArray();
            _channels.Clear();
            _callbacks.Clear();
        }

        _dwellTimer?.Dispose();
        foreach (var channel in channelsToComplete)
        {
            channel.Writer.TryComplete();
        }
    }

    private void OnDwellTimerTick(object? state) => _dispatcher.RunTimerSafely(() => _ = EvaluateDwellTimers());

    private void UnsubscribeCallback(long id)
    {
        lock (_gate)
        {
            _callbacks.Remove(id);
        }
    }

    private GeofenceDispatchBatch EvaluateSampleLocked(EvaluatedGeofenceSample sample)
    {
        foreach (var zone in _zones.Values)
        {
            if (zone.MeasuresDistances)
            {
                AnalysisProjection.EnsurePlanarMeasurementAllowed(sample.ProjectedPoint, _options.AnalysisOptions);
            }

            AnalysisProjection.EnsureComparableWithFence(zone.ActiveGeometry, sample.ProjectedPoint, _options.AnalysisOptions);
        }

        var events = new List<GeofenceEvent>();
        foreach (var zone in _zones.Values)
        {
            EvaluateZoneLocked(zone, sample, events);
        }

        return CreateDispatchBatchLocked(events);
    }

    private void EvaluateZoneLocked(PreparedGeofenceZone zone, EvaluatedGeofenceSample sample, List<GeofenceEvent> events)
    {
        var key = new TrackZoneKey(zone.ZoneId, sample.TrackId ?? string.Empty);
        if (_states.TryGetValue(key, out var state) && state.IsInside)
        {
            if (GeofenceMonitorSupport.EvaluateInsideState(zone, sample, state) is { } insideEvent)
            {
                events.Add(insideEvent);
            }

            return;
        }

        _states[key] = GeofenceMonitorSupport.EvaluateOutsideState(zone, sample, events);
    }

    private GeofenceDispatchBatch EvaluateDwellTimersLocked(DateTimeOffset now)
    {
        var events = new List<GeofenceEvent>();
        foreach (var pair in _states)
        {
            if (!_zones.TryGetValue(pair.Key.ZoneId, out var zone) || !pair.Value.IsInside)
            {
                continue;
            }

            var trackId = string.IsNullOrEmpty(pair.Key.TrackId) ? null : pair.Key.TrackId;
            var dwellEvent = GeofenceMonitorSupport.TryCreateDwellEvent(zone, trackId, new GeofenceDwellCheck(pair.Value, now));
            if (dwellEvent is not null)
            {
                events.Add(dwellEvent);
            }
        }

        return CreateDispatchBatchLocked(events);
    }

    private GeofenceDispatchBatch CreateDispatchBatchLocked(List<GeofenceEvent> events)
        => events.Count == 0
            ? GeofenceDispatchBatch.Empty
            : new GeofenceDispatchBatch(events.ToArray(), _callbacks.Values.ToArray(), _channels.Values.ToArray());

    private void PruneRemovedZoneStatesLocked()
    {
        var staleKeys = _states.Keys.Where(k => !_zones.ContainsKey(k.ZoneId)).ToArray();
        foreach (var key in staleKeys)
        {
            _states.Remove(key);
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private sealed class CallbackUnsubscriber(GeofenceMonitor monitor, long id) : IDisposable
    {
        public void Dispose() => monitor.UnsubscribeCallback(id);
    }
}
