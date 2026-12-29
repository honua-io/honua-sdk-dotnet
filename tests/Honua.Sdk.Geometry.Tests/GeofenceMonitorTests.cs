// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public sealed class GeofenceMonitorTests
{
    private static readonly GeometryFactory ProjectedFactory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 3857);

    private static readonly GeometryFactory Wgs84Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    [Fact]
    public void ProcessPosition_WithHysteresis_SuppressesExitJitterUntilBeyondHysteresisDistance()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor(
            [CreateSquareZone("yard", hysteresis: 3)],
            new GeofenceMonitorOptions { DwellDuration = TimeSpan.FromMinutes(2) });

        var enter = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, "truck-1"));
        var jitter = monitor.ProcessPosition(CreatePosition(new Coordinate(12, 5), t0.AddSeconds(30), "truck-1"));
        var backIn = monitor.ProcessPosition(CreatePosition(new Coordinate(8, 5), t0.AddSeconds(60), "truck-1"));
        var exit = monitor.ProcessPosition(CreatePosition(new Coordinate(14, 5), t0.AddSeconds(90), "truck-1"));

        Assert.Equal(GeofenceEventKind.Enter, Assert.Single(enter).Kind);
        Assert.Empty(jitter);
        Assert.Empty(backIn);
        var exitEvent = Assert.Single(exit);
        Assert.Equal(GeofenceEventKind.Exit, exitEvent.Kind);
        Assert.InRange(exitEvent.Distance, 3.9, 4.1);
        Assert.Equal(TimeSpan.FromSeconds(90), exitEvent.DwellDuration);
    }

    [Fact]
    public void ProcessPosition_DwellThreshold_EmitsDwellOncePerVisitAndResetsAfterExit()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor(
            [CreateSquareZone("yard", dwell: TimeSpan.FromMinutes(5))]);

        var enter = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, "truck-1"));
        var beforeDwell = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0.AddMinutes(4), "truck-1"));
        var dwell = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0.AddMinutes(5), "truck-1"));
        var stillInside = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0.AddMinutes(7), "truck-1"));
        var exit = monitor.ProcessPosition(CreatePosition(new Coordinate(25, 5), t0.AddMinutes(8), "truck-1"));
        var reEnter = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0.AddMinutes(10), "truck-1"));
        var secondDwell = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0.AddMinutes(16), "truck-1"));

        Assert.Equal(GeofenceEventKind.Enter, Assert.Single(enter).Kind);
        Assert.Empty(beforeDwell);
        var dwellEvent = Assert.Single(dwell);
        Assert.Equal(GeofenceEventKind.Dwell, dwellEvent.Kind);
        Assert.Equal(TimeSpan.FromMinutes(5), dwellEvent.DwellDuration);
        Assert.Empty(stillInside);
        Assert.Equal(GeofenceEventKind.Exit, Assert.Single(exit).Kind);
        Assert.Equal(GeofenceEventKind.Enter, Assert.Single(reEnter).Kind);
        Assert.Equal(GeofenceEventKind.Dwell, Assert.Single(secondDwell).Kind);
    }

    [Fact]
    public void EvaluateDwellTimers_WithDeterministicTimeProvider_EmitsDwellWithoutNewPosition()
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        using var monitor = new GeofenceMonitor(
            [CreateSquareZone("yard", dwell: TimeSpan.FromSeconds(30))],
            new GeofenceMonitorOptions { TimeProvider = clock });

        monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), start, "truck-1"));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Empty(monitor.EvaluateDwellTimers());

        clock.Advance(TimeSpan.FromSeconds(15));
        var due = monitor.EvaluateDwellTimers();

        var dwell = Assert.Single(due);
        Assert.Equal(GeofenceEventKind.Dwell, dwell.Kind);
        Assert.Equal(TimeSpan.FromSeconds(35), dwell.DwellDuration);
        Assert.Empty(monitor.EvaluateDwellTimers());
    }

    [Fact]
    public void AutomaticDwellTimer_ThrowingSubscriber_IsContainedAndReportsErrorWithoutBlockingOthers()
    {
        var start = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var clock = new ManualTimeProvider(start);
        var errors = new List<Exception>();
        var observed = new List<GeofenceEventKind>();
        using var monitor = new GeofenceMonitor(
            [CreateSquareZone("yard", dwell: TimeSpan.FromSeconds(10))],
            new GeofenceMonitorOptions
            {
                TimeProvider = clock,
                DwellCheckInterval = TimeSpan.FromSeconds(5),
                OnSubscriberError = errors.Add,
            });

        using var failing = monitor.Subscribe(ev =>
        {
            if (ev.Kind == GeofenceEventKind.Dwell)
            {
                throw new InvalidOperationException("Subscriber failure");
            }
        });
        using var healthy = monitor.Subscribe(ev => observed.Add(ev.Kind));

        monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), start, "truck-1"));
        clock.Advance(TimeSpan.FromSeconds(15));
        clock.FireTimers();

        Assert.Equal([GeofenceEventKind.Enter, GeofenceEventKind.Dwell], observed);
        Assert.Equal("Subscriber failure", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task WatchEventsAsync_AndCallbackSubscribe_DeliverEnterDwellAndExit()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor(
            [CreateSquareZone("yard", dwell: TimeSpan.FromSeconds(10))]);
        var callbackEvents = new List<GeofenceEventKind>();
        using var subscription = monitor.Subscribe(ev => callbackEvents.Add(ev.Kind));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var enumerator = monitor.WatchEventsAsync(cts.Token).GetAsyncEnumerator(cts.Token);
        var firstMove = enumerator.MoveNextAsync().AsTask();

        monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, "truck-1"));
        monitor.EvaluateDwellTimers(t0.AddSeconds(15));
        monitor.ProcessPosition(CreatePosition(new Coordinate(25, 5), t0.AddSeconds(20), "truck-1"));

        var watched = new List<GeofenceEventKind>();
        Assert.True(await firstMove);
        watched.Add(enumerator.Current.Kind);
        Assert.True(await enumerator.MoveNextAsync());
        watched.Add(enumerator.Current.Kind);
        Assert.True(await enumerator.MoveNextAsync());
        watched.Add(enumerator.Current.Kind);

        Assert.Equal([GeofenceEventKind.Enter, GeofenceEventKind.Dwell, GeofenceEventKind.Exit], watched);
        Assert.Equal([GeofenceEventKind.Enter, GeofenceEventKind.Dwell, GeofenceEventKind.Exit], callbackEvents);
    }

    [Fact]
    public async Task ProcessPosition_ConcurrentExitDuringEnterCallback_PreservesFifoTransitionOrder()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor([CreateSquareZone("yard")]);
        var delivered = new List<GeofenceEventKind>();
        using var enterStarted = new ManualResetEventSlim();
        using var allowEnterFinish = new ManualResetEventSlim();

        using var sub = monitor.Subscribe(ev =>
        {
            if (ev.Kind == GeofenceEventKind.Enter)
            {
                enterStarted.Set();
                allowEnterFinish.Wait(TimeSpan.FromSeconds(5));
            }

            delivered.Add(ev.Kind);
        });

        var enterTask = Task.Run(() => monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, "truck-1")));
        Assert.True(enterStarted.Wait(TimeSpan.FromSeconds(5)));

        var exitTask = Task.Run(() => monitor.ProcessPosition(CreatePosition(new Coordinate(25, 5), t0.AddSeconds(5), "truck-1")));
        await exitTask;
        allowEnterFinish.Set();
        await enterTask;

        Assert.Equal([GeofenceEventKind.Enter, GeofenceEventKind.Exit], delivered);
    }

    [Fact]
    public async Task ProcessStreamAsync_EmitsEventsAndIsolatesTracks()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor([CreateSquareZone("yard")]);

        var emitted = new List<GeofenceEvent>();
        await foreach (var ev in monitor.ProcessStreamAsync(StreamPositions(
            [
                CreatePosition(new Coordinate(5, 5), t0, "truck-1"),
                CreatePosition(new Coordinate(5, 5), t0.AddSeconds(1), "truck-2"),
                CreatePosition(new Coordinate(25, 5), t0.AddSeconds(2), "truck-1"),
            ])))
        {
            emitted.Add(ev);
        }

        Assert.Equal(3, emitted.Count);
        Assert.Equal(("truck-1", GeofenceEventKind.Enter), (emitted[0].TrackId, emitted[0].Kind));
        Assert.Equal(("truck-2", GeofenceEventKind.Enter), (emitted[1].TrackId, emitted[1].Kind));
        Assert.Equal(("truck-1", GeofenceEventKind.Exit), (emitted[2].TrackId, emitted[2].Kind));

        monitor.ResetTrack("truck-2");
        Assert.DoesNotContain(monitor.GetStates(), s => s.TrackId == "truck-2");
    }

    [Fact]
    public void ReplaceZones_FromWktAndGeoJson_ProjectsWgs84AndPrunesRemovedZoneState()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var wktZone = GeofenceZone.FromWkt(
            "honolulu-wkt",
            "POLYGON((-157.86 21.30, -157.85 21.30, -157.85 21.31, -157.86 21.31, -157.86 21.30))");
        var geoJsonZone = GeofenceZone.FromGeoJson(
            "honolulu-geojson",
            """{"type":"Polygon","coordinates":[[[-157.86,21.30],[-157.85,21.30],[-157.85,21.31],[-157.86,21.31],[-157.86,21.30]]]}""");

        using var monitor = new GeofenceMonitor(
            [wktZone],
            new GeofenceMonitorOptions
            {
                HysteresisDistance = 50,
                AnalysisOptions = new PlanarGeometryAnalysisOptions
                {
                    AnalysisSpatialReference = HonuaSpatialReference.WebMercator,
                },
            });

        var position = new HonuaGeofencePosition
        {
            Location = Wgs84Factory.CreatePoint(new Coordinate(-157.855, 21.305)),
            Timestamp = t0,
            TrackId = "device-1",
        };
        Assert.Equal("honolulu-wkt", Assert.Single(monitor.ProcessPosition(position)).ZoneId);

        monitor.ReplaceZones([geoJsonZone]);
        Assert.Equal(["honolulu-geojson"], monitor.ZoneIds);
        Assert.Empty(monitor.GetStates());
        Assert.Equal("honolulu-geojson", Assert.Single(monitor.ProcessPosition(position)).ZoneId);
    }

    [Fact]
    public void ProcessPosition_MixedZoneSridMismatch_LeavesStateUntouched()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        var wgsZone = GeofenceZone.FromWkt(
            "wgs",
            "POLYGON((-157.86 21.30, -157.85 21.30, -157.85 21.31, -157.86 21.31, -157.86 21.30))");
        using var monitor = new GeofenceMonitor([CreateSquareZone("projected"), wgsZone]);

        Assert.Throws<InvalidOperationException>(() =>
            monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, "truck-1")));
        Assert.Empty(monitor.GetStates());
    }

    [Fact]
    public async Task ProcessPosition_ConcurrentTracks_IsThreadSafe()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor([CreateSquareZone("yard")]);

        var tasks = Enumerable.Range(0, 16).Select(index => Task.Run(() =>
        {
            var trackId = $"unit-{index}";
            var enter = monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, trackId));
            var exit = monitor.ProcessPosition(CreatePosition(new Coordinate(25, 5), t0.AddSeconds(5), trackId));
            Assert.Equal(GeofenceEventKind.Enter, Assert.Single(enter).Kind);
            Assert.Equal(GeofenceEventKind.Exit, Assert.Single(exit).Kind);
        }));

        await Task.WhenAll(tasks);
        Assert.Equal(16, monitor.GetStates().Count);
    }

    [Fact]
    public void GeographicHysteresisWithoutProjection_ThrowsInvalidOperationException()
    {
        var wgsZone = GeofenceZone.FromWkt(
            "honolulu",
            "POLYGON((-157.86 21.30, -157.85 21.30, -157.85 21.31, -157.86 21.31, -157.86 21.30))");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            new GeofenceMonitor([wgsZone], new GeofenceMonitorOptions { HysteresisDistance = 25 }));
        Assert.Contains("EPSG:4326", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WatchEventsAsync_UsesBoundedChannelDroppingOldestOnBurst()
    {
        var t0 = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);
        using var monitor = new GeofenceMonitor(
            [CreateSquareZone("yard")],
            new GeofenceMonitorOptions { WatchChannelCapacity = 2 });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var enumerator = monitor.WatchEventsAsync(cts.Token).GetAsyncEnumerator(cts.Token);
        var pendingFirst = enumerator.MoveNextAsync().AsTask();

        monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0, "t-1"));
        Assert.True(await pendingFirst);
        Assert.Equal("t-1", enumerator.Current.TrackId);

        for (var i = 2; i <= 6; i++)
        {
            monitor.ProcessPosition(CreatePosition(new Coordinate(5, 5), t0.AddSeconds(i), $"t-{i}"));
        }

        Assert.True(await enumerator.MoveNextAsync());
        var firstRetained = enumerator.Current.TrackId;
        Assert.True(await enumerator.MoveNextAsync());
        var secondRetained = enumerator.Current.TrackId;
        Assert.Equal("t-5", firstRetained);
        Assert.Equal("t-6", secondRetained);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new GeofenceMonitor(new GeofenceMonitorOptions { WatchChannelCapacity = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => monitor.WatchEventsAsync(capacity: 0));
    }

    [Theory]
    [InlineData(25, null)]
    [InlineData(0, 25.0)]
    public void DistanceOnAnUnlabelledFence_WithAPositionInDegrees_IsRefused(double buffer, double? hysteresis)
    {
        var zone = CreateSquareZone("yard", hysteresis) with { BufferDistance = buffer };
        zone.Geometry.SRID = 0;
        using var monitor = new GeofenceMonitor([zone]);

        var error = Assert.Throws<InvalidOperationException>(() => monitor.ProcessPosition(InDegrees(5, 5)));

        Assert.Contains("degrees", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExitFromAGeographicFence_StatesThatTheDistanceIsInDegrees()
    {
        var zone = GeofenceZone.FromWkt("yard", "POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))");
        using var monitor = new GeofenceMonitor([zone]);
        monitor.ProcessPosition(InDegrees(5, 5));

        var exit = Assert.Single(monitor.ProcessPosition(InDegrees(12, 5)));

        Assert.Equal((2, true), (exit.Distance, exit.IsDistanceInDegrees));
    }

    [Theory]
    [InlineData(4326, true)]
    [InlineData(3857, false)]
    public void Evaluation_StatesWhetherTheDistanceIsInDegrees(int srid, bool isInDegrees)
    {
        var fence = CreateSquareZone("yard").Geometry;
        fence.SRID = srid;
        var evaluator = new HonuaGeofenceEvaluator([new HonuaGeofenceDefinition { GeofenceId = "yard", Geometry = fence }]);

        var evaluation = Assert.Single(evaluator.Evaluate(new HonuaGeofencePosition { Location = new Point(12, 5) { SRID = srid } }));

        Assert.Equal((2, isInDegrees), (evaluation.Distance, evaluation.IsDistanceInDegrees));
    }

    [Fact]
    public void EventsOfAnUnlabelledFence_StateTheUnitOfThePosition()
    {
        var zone = CreateSquareZone("yard", dwell: TimeSpan.Zero);
        zone.Geometry.SRID = 0;
        using var monitor = new GeofenceMonitor(
            [zone], new GeofenceMonitorOptions { AnalysisOptions = new() { SourceSpatialReference = HonuaSpatialReference.Wgs84 } });

        var events = monitor.ProcessPosition(InDegrees(5, 5));

        Assert.Equal([(GeofenceEventKind.Enter, true), (GeofenceEventKind.Dwell, true)], events.Select(e => (e.Kind, e.IsDistanceInDegrees)));
    }

    [Fact]
    public void BufferedFenceMeasuredInDegrees_KeepsItsUnit()
    {
        var fence = new Polygon(new LinearRing([new(0, 0), new(10, 0), new(10, 10), new(0, 0)])) { SRID = 4326 };
        var position = InDegrees(5, 2);
        var options = new PlanarGeometryAnalysisOptions { AllowGeographicMeasurements = true };
        var evaluator = new HonuaGeofenceEvaluator([new HonuaGeofenceDefinition { GeofenceId = "yard", Geometry = fence, BufferDistance = 1 }], options);
        using var monitor = new GeofenceMonitor(
            [new GeofenceZone { ZoneId = "yard", Geometry = fence, BufferDistance = 1 }],
            new GeofenceMonitorOptions { AnalysisOptions = options });

        Assert.True(Assert.Single(evaluator.Evaluate(position)).IsDistanceInDegrees);
        Assert.True(Assert.Single(monitor.ProcessPosition(position)).IsDistanceInDegrees);
    }

    private static HonuaGeofencePosition InDegrees(double x, double y) => new() { Location = new Point(x, y) { SRID = 4326 } };

    private static GeofenceZone CreateSquareZone(string zoneId, double? hysteresis = null, TimeSpan? dwell = null) => new()
    {
        ZoneId = zoneId,
        Geometry = ProjectedFactory.CreatePolygon(
        [
            new Coordinate(0, 0),
            new Coordinate(10, 0),
            new Coordinate(10, 10),
            new Coordinate(0, 10),
            new Coordinate(0, 0),
        ]),
        HysteresisDistance = hysteresis,
        DwellDuration = dwell,
        Metadata = new Dictionary<string, string> { ["site"] = "harbor" },
    };

    private static HonuaGeofencePosition CreatePosition(Coordinate coordinate, DateTimeOffset timestamp, string trackId) => new()
    {
        Location = ProjectedFactory.CreatePoint(coordinate),
        Timestamp = timestamp,
        TrackId = trackId,
    };

    private static async IAsyncEnumerable<HonuaGeofencePosition> StreamPositions(IEnumerable<HonuaGeofencePosition> positions)
    {
        foreach (var position in positions)
        {
            yield return position;
            await Task.Yield();
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _utcNow = initialUtc;

        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public void FireTimers()
        {
            foreach (var timer in _timers.ToArray())
            {
                timer.Fire();
            }
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state);
            _timers.Add(timer);
            return timer;
        }

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            private bool _disposed;

            public void Fire()
            {
                if (!_disposed)
                {
                    callback(state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => !_disposed;
            public void Dispose() => _disposed = true;
            public ValueTask DisposeAsync()
            {
                _disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }
}
