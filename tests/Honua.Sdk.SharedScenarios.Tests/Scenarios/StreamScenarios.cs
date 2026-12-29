using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Honua.Sdk.SharedScenarios.Tests.Live;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Live feature stream subscriptions across cuts and refused reconnects.</summary>
internal static class StreamScenarios
{
    private const int Layer = ConformanceLayers.Editable;
    private const string StreamPathPattern = "(?i)/api/v1/streaming/features$";
    private const string ChangeEventText = "feature-change";
    private const string StatusPrefix = "w10-live-";
    private const int CutAfterEvents = 30;
    private const int UpdatesBeforeReconnect = 90;
    private const int TotalUpdates = 100;
    private const int RefusedReconnects = 5;
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);
    private static readonly Regex StreamPath = new(StreamPathPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static Task FollowLiveUpdatesAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("stream", async () =>
        {
            var id = run.Environment.Expected("layers.editable.firstRow.id").GetInt64();
            var source = new FeatureSource { ServiceId = ConformanceLayers.Service, LayerId = Layer };
            var state = CreateLiveStreamState();

            using var subscriptionCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var consumer = Task.Run(
                () => ConsumeStreamAsync(run, source, state, subscriptionCts.Token),
                subscriptionCts.Token);

            try
            {
                await RunLiveUpdateSequenceAsync(run, id, state, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await StopConsumerAsync(subscriptionCts, consumer, cancellationToken).ConfigureAwait(false);
            }
        });

    private static LiveStreamState CreateLiveStreamState()
        => new(
            Enumerable.Range(1, TotalUpdates).Select(StatusFor).ToHashSet(StringComparer.Ordinal),
            Enumerable.Range(UpdatesBeforeReconnect + 1, TotalUpdates - UpdatesBeforeReconnect)
                .Select(StatusFor)
                .ToHashSet(StringComparer.Ordinal));

    private static async Task RunLiveUpdateSequenceAsync(
        ScenarioRun run,
        long id,
        LiveStreamState state,
        CancellationToken cancellationToken)
    {
        await state.Subscribed.Task.WaitAsync(WaitLimit, cancellationToken).ConfigureAwait(false);
        await ArmCutsAsync(run.Traffic, cancellationToken).ConfigureAwait(false);

        var armedRefusals = await SendUpdatesUntilReconnectAsync(run, id, cancellationToken).ConfigureAwait(false);
        var secondCut = await WaitForSecondCutAsync(run.Traffic, cancellationToken).ConfigureAwait(false);
        if (!armedRefusals)
        {
            await ArmRefusalsAsync(run.Traffic, cancellationToken).ConfigureAwait(false);
        }

        await WaitForReconnectAsync(run.Traffic, secondCut, cancellationToken).ConfigureAwait(false);
        await ApplyStatusRangeAsync(run, id, UpdatesBeforeReconnect + 1, TotalUpdates, cancellationToken)
            .ConfigureAwait(false);

        await WaitUntilAsync(
            () => Task.FromResult(state.ChangesAfterReconnect.Count >= TotalUpdates - UpdatesBeforeReconnect),
            cancellationToken).ConfigureAwait(false);

        await RecordObservationsAsync(run, secondCut, state, cancellationToken).ConfigureAwait(false);
    }

    private static async Task ConsumeStreamAsync(
        ScenarioRun run,
        FeatureSource source,
        LiveStreamState state,
        CancellationToken cancellationToken)
    {
        var request = new FeatureStreamSubscribeRequest
        {
            SubscriptionId = $"w10-{Guid.NewGuid():N}",
            Source = source
        };
        await foreach (var item in run.Clients.FeatureStream.SubscribeAsync(request, cancellationToken).ConfigureAwait(false))
        {
            RecordStreamEvent(item, state);
        }
    }

    private static void RecordStreamEvent(FeatureStreamEvent item, LiveStreamState state)
    {
        if (item.DroppedEventCount > 0)
        {
            Interlocked.Add(ref state.GapNoticeCount, (int)Math.Min(item.DroppedEventCount, int.MaxValue));
        }

        if (item.Kind == FeatureStreamEventKind.Subscribed)
        {
            state.Subscribed.TrySetResult();
            return;
        }

        if (item.Kind == FeatureStreamEventKind.Error)
        {
            if (IsGapError(item))
            {
                Interlocked.Increment(ref state.GapNoticeCount);
            }

            return;
        }

        if (item.Kind is not (FeatureStreamEventKind.Insert or FeatureStreamEventKind.Update or FeatureStreamEventKind.Delete))
        {
            return;
        }

        var status = item.Attributes.TryGetValue("status", out var statusValue) && statusValue.ValueKind == JsonValueKind.String
            ? statusValue.GetString()
            : null;
        if (status is not null && state.ExpectedStatuses.Contains(status))
        {
            state.SeenChanges.TryAdd(status, 0);
            if (state.AfterReconnectStatuses.Contains(status))
            {
                state.ChangesAfterReconnect.TryAdd(status, 0);
            }
        }
        else
        {
            Interlocked.Increment(ref state.UnknownChangeCount);
        }
    }

    private static bool IsGapError(FeatureStreamEvent item)
        => item.Error?.Details is { } details
            && (details.Contains("reset", StringComparison.OrdinalIgnoreCase)
                || details.Contains("gap", StringComparison.OrdinalIgnoreCase));

    private static async Task<bool> SendUpdatesUntilReconnectAsync(
        ScenarioRun run,
        long id,
        CancellationToken cancellationToken)
    {
        var armedRefusals = false;
        for (var update = 1; update <= UpdatesBeforeReconnect; update++)
        {
            await ApplyStatusAsync(run, id, StatusFor(update), cancellationToken).ConfigureAwait(false);
            if (!armedRefusals && update >= CutAfterEvents * 2)
            {
                var cuts = await CountStreamEventsAsync(run.Traffic, "stream-cut", cancellationToken).ConfigureAwait(false);
                if (cuts >= 2)
                {
                    await ArmRefusalsAsync(run.Traffic, cancellationToken).ConfigureAwait(false);
                    armedRefusals = true;
                }
            }
        }

        return armedRefusals;
    }

    private static async Task ApplyStatusRangeAsync(
        ScenarioRun run,
        long id,
        int firstUpdate,
        int lastUpdate,
        CancellationToken cancellationToken)
    {
        for (var update = firstUpdate; update <= lastUpdate; update++)
        {
            await ApplyStatusAsync(run, id, StatusFor(update), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task RecordObservationsAsync(
        ScenarioRun run,
        ProxyLogEntry secondCut,
        LiveStreamState state,
        CancellationToken cancellationToken)
    {
        var (attemptCount, delays) = MeasureReconnects(
            await run.Traffic.LogAsync(cancellationToken).ConfigureAwait(false),
            secondCut.Sequence,
            secondCut.At);

        run.Observations["distinctChangeCount"] = state.SeenChanges.Count;
        run.Observations["unknownChangeCount"] = Volatile.Read(ref state.UnknownChangeCount);
        run.Observations["changesAfterReconnectCount"] = state.ChangesAfterReconnect.Count;
        run.Observations["gapNoticeCount"] = Volatile.Read(ref state.GapNoticeCount);
        run.Observations["reconnectAttemptCount"] = attemptCount;
        run.Observations["reconnectDelays"] = delays;
    }

    private static async Task StopConsumerAsync(
        CancellationTokenSource subscriptionCts,
        Task consumer,
        CancellationToken cancellationToken)
    {
        await subscriptionCts.CancelAsync().ConfigureAwait(false);
        try
        {
            await consumer.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Ending the subscription completes the scenario.
        }
    }

    private static Task ArmCutsAsync(TrafficRecorder traffic, CancellationToken cancellationToken)
        => traffic.ArmAsync(
            new
            {
                kind = "cut",
                times = 2,
                afterEvents = CutAfterEvents,
                eventText = ChangeEventText,
                match = new { method = "GET", path = StreamPathPattern }
            },
            cancellationToken);

    private sealed class LiveStreamState(HashSet<string> expectedStatuses, HashSet<string> afterReconnectStatuses)
    {
        public HashSet<string> ExpectedStatuses { get; } = expectedStatuses;
        public HashSet<string> AfterReconnectStatuses { get; } = afterReconnectStatuses;
        public TaskCompletionSource Subscribed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentDictionary<string, byte> SeenChanges { get; } = new(StringComparer.Ordinal);
        public ConcurrentDictionary<string, byte> ChangesAfterReconnect { get; } = new(StringComparer.Ordinal);
        public int UnknownChangeCount;
        public int GapNoticeCount;
    }

    /// <summary>Counts stream connection attempts after the second cut and measures the wait before each one.</summary>
    internal static (int AttemptCount, double[] Delays) MeasureReconnects(
        IReadOnlyList<ProxyLogEntry> entries,
        long secondCutSequence,
        double secondCutAt)
    {
        var attempts = entries
            .Where(entry => entry.Event == "response"
                && entry.Sequence > secondCutSequence
                && IsStreamRequest(entry)
                && entry.Outcome is "connection-refused" or "forwarded")
            .OrderBy(entry => entry.Sequence)
            .ToArray();

        var delays = new double[attempts.Length];
        var previousAt = secondCutAt;
        for (var i = 0; i < attempts.Length; i++)
        {
            delays[i] = Math.Max(0, attempts[i].At - previousAt);
            previousAt = attempts[i].At;
        }

        return (attempts.Length, delays);
    }

    private static string StatusFor(int index) => string.Concat(StatusPrefix, index.ToString(CultureInfo.InvariantCulture));

    private static bool IsStreamRequest(ProxyLogEntry entry)
        => string.Equals(entry.Method, "GET", StringComparison.OrdinalIgnoreCase) && StreamPath.IsMatch(entry.Path);

    private static Task ArmRefusalsAsync(TrafficRecorder traffic, CancellationToken cancellationToken)
        => traffic.ArmAsync(
            new { kind = "refuse", times = RefusedReconnects, match = new { method = "GET", path = StreamPathPattern } },
            cancellationToken);

    private static async Task ApplyStatusAsync(ScenarioRun run, long id, string status, CancellationToken cancellationToken)
    {
        var request = LayerReader.Setting(id, "status", status) with
        {
            Source = new FeatureSource { ServiceId = ConformanceLayers.Service, LayerId = Layer }
        };
        var receipt = await run.Clients.FeatureServer.ApplyEditsAsync(request, cancellationToken).ConfigureAwait(false);
        if (!receipt.Succeeded)
        {
            throw new InvalidOperationException($"Update '{status}' failed: {receipt.Error?.Message}");
        }
    }

    private static async Task<int> CountStreamEventsAsync(
        TrafficRecorder traffic, string outcome, CancellationToken cancellationToken)
    {
        var entries = await traffic.LogAsync(cancellationToken).ConfigureAwait(false);
        return entries.Count(entry => entry.Event == "response" && IsStreamRequest(entry) && entry.Outcome == outcome);
    }

    private static async Task<ProxyLogEntry> WaitForSecondCutAsync(TrafficRecorder traffic, CancellationToken cancellationToken)
    {
        ProxyLogEntry? secondCut = null;
        await WaitUntilAsync(async () =>
        {
            var entries = await traffic.LogAsync(cancellationToken).ConfigureAwait(false);
            var cuts = entries
                .Where(entry => entry.Event == "response" && IsStreamRequest(entry) && entry.Outcome == "stream-cut")
                .OrderBy(entry => entry.Sequence)
                .ToArray();
            if (cuts.Length >= 2)
            {
                secondCut = cuts[1];
                return true;
            }

            return false;
        }, cancellationToken).ConfigureAwait(false);
        return secondCut!;
    }

    private static Task WaitForReconnectAsync(
        TrafficRecorder traffic, ProxyLogEntry secondCut, CancellationToken cancellationToken)
        => WaitUntilAsync(async () =>
        {
            var entries = await traffic.LogAsync(cancellationToken).ConfigureAwait(false);
            return entries.Any(entry => entry.Event == "response"
                && entry.Sequence > secondCut.Sequence
                && IsStreamRequest(entry)
                && entry.Outcome == "forwarded");
        }, cancellationToken);

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + WaitLimit;
        while (!await predicate().ConfigureAwait(false))
        {
            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException($"Timed out after {WaitLimit.TotalSeconds:0}s waiting for the live stream.");
            }

            await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
        }
    }
}
