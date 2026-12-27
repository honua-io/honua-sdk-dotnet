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
            var expectedStatuses = Enumerable.Range(1, TotalUpdates)
                .Select(StatusFor)
                .ToHashSet(StringComparer.Ordinal);
            var afterReconnectStatuses = Enumerable.Range(UpdatesBeforeReconnect + 1, TotalUpdates - UpdatesBeforeReconnect)
                .Select(StatusFor)
                .ToHashSet(StringComparer.Ordinal);

            var subscribed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var seenChanges = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            var changesAfterReconnect = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            var unknownChangeCount = 0;
            var gapNoticeCount = 0;

            using var subscriptionCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var consumer = Task.Run(async () =>
            {
                var request = new FeatureStreamSubscribeRequest
                {
                    SubscriptionId = $"w10-{Guid.NewGuid():N}",
                    Source = source
                };
                await foreach (var item in run.Clients.FeatureStream.SubscribeAsync(request, subscriptionCts.Token).ConfigureAwait(false))
                {
                    if (item.DroppedEventCount > 0)
                    {
                        Interlocked.Add(ref gapNoticeCount, (int)Math.Min(item.DroppedEventCount, int.MaxValue));
                    }

                    if (item.Kind == FeatureStreamEventKind.Subscribed)
                    {
                        subscribed.TrySetResult();
                        continue;
                    }

                    if (item.Kind == FeatureStreamEventKind.Error)
                    {
                        if (item.Error?.Details is { } details &&
                            (details.Contains("reset", StringComparison.OrdinalIgnoreCase) ||
                             details.Contains("gap", StringComparison.OrdinalIgnoreCase)))
                        {
                            Interlocked.Increment(ref gapNoticeCount);
                        }

                        continue;
                    }

                    if (item.Kind is not (FeatureStreamEventKind.Insert or FeatureStreamEventKind.Update or FeatureStreamEventKind.Delete))
                    {
                        continue;
                    }

                    var status = item.Attributes.TryGetValue("status", out var statusValue) && statusValue.ValueKind == JsonValueKind.String
                        ? statusValue.GetString()
                        : null;
                    if (status is not null && expectedStatuses.Contains(status))
                    {
                        seenChanges.TryAdd(status, 0);
                        if (afterReconnectStatuses.Contains(status))
                        {
                            changesAfterReconnect.TryAdd(status, 0);
                        }
                    }
                    else
                    {
                        Interlocked.Increment(ref unknownChangeCount);
                    }
                }
            }, subscriptionCts.Token);

            try
            {
                await subscribed.Task.WaitAsync(WaitLimit, cancellationToken).ConfigureAwait(false);
                await run.Traffic.ArmAsync(
                    new
                    {
                        kind = "cut",
                        times = 2,
                        afterEvents = CutAfterEvents,
                        eventText = ChangeEventText,
                        match = new { method = "GET", path = StreamPathPattern }
                    },
                    cancellationToken).ConfigureAwait(false);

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

                var secondCut = await WaitForSecondCutAsync(run.Traffic, cancellationToken).ConfigureAwait(false);
                if (!armedRefusals)
                {
                    await ArmRefusalsAsync(run.Traffic, cancellationToken).ConfigureAwait(false);
                }

                await WaitForReconnectAsync(run.Traffic, secondCut, cancellationToken).ConfigureAwait(false);
                for (var update = UpdatesBeforeReconnect + 1; update <= TotalUpdates; update++)
                {
                    await ApplyStatusAsync(run, id, StatusFor(update), cancellationToken).ConfigureAwait(false);
                }

                await WaitUntilAsync(
                    () => Task.FromResult(changesAfterReconnect.Count >= TotalUpdates - UpdatesBeforeReconnect),
                    cancellationToken).ConfigureAwait(false);

                var (attemptCount, delays) = MeasureReconnects(
                    await run.Traffic.LogAsync(cancellationToken).ConfigureAwait(false),
                    secondCut.Sequence,
                    secondCut.At);

                run.Observations["distinctChangeCount"] = seenChanges.Count;
                run.Observations["unknownChangeCount"] = Volatile.Read(ref unknownChangeCount);
                run.Observations["changesAfterReconnectCount"] = changesAfterReconnect.Count;
                run.Observations["gapNoticeCount"] = Volatile.Read(ref gapNoticeCount);
                run.Observations["reconnectAttemptCount"] = attemptCount;
                run.Observations["reconnectDelays"] = delays;
            }
            finally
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
        });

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
