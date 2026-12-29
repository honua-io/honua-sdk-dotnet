using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.SharedScenarios.Tests.Live;
using Honua.Sdk.SharedScenarios.Tests.Offline;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Queued edits and synchronization with the SDK's offline engine.</summary>
internal static class OfflineScenarios
{
    private const int Editable = ConformanceLayers.Editable;
    private const int Replica = ConformanceLayers.Replica;

    public static Task KeepOrderAfterRetryAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("drain", async () =>
        {
            var id = run.Environment.Expected("layers.editable.firstRow.id").GetInt64();
            using var offline = Open(run, PublishedLayer.Editable);
            await offline.QueueStatusAsync(id, "first", cancellationToken).ConfigureAwait(false);
            await offline.QueueStatusAsync(id, "second", cancellationToken).ConfigureAwait(false);
            await run.Traffic.ArmAsync(
                new { kind = "respond", status = 503, match = new { method = "POST", path = "(?i)/applyEdits$" } },
                cancellationToken).ConfigureAwait(false);
            await offline.DrainUntilEmptyAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["refusedEditCount"] = await run.Traffic.CountFaultsAsync("respond", cancellationToken).ConfigureAwait(false);
            run.Observations["pendingCount"] = offline.Queue.UnsentCount;
            run.Observations["finalStatus"] = await run.Environment.Truth
                .StatusAsync(Editable, id, cancellationToken).ConfigureAwait(false);
        });

    public static Task IsolateBadEditAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("drain", async () =>
        {
            long[] updated = [726000001, 726000002, 726000003, 726000004, 726999999];
            long[] deleted = [726000010, 726000011, 726000012];
            using var offline = Open(run, PublishedLayer.Editable);
            foreach (var id in updated)
            {
                await offline.QueueStatusAsync(id, "queued", cancellationToken).ConfigureAwait(false);
            }

            await offline.QueueDeleteAsync(deleted, cancellationToken).ConfigureAwait(false);
            await offline.DrainUntilEmptyAsync(cancellationToken).ConfigureAwait(false);
            var truth = run.Environment.Truth;
            var applied = await truth.AttributesAsync(Editable, "status = 'queued'", cancellationToken).ConfigureAwait(false);
            run.Observations["appliedIds"] = applied.Select(row => row.GetProperty("objectid").GetInt64()).Order().ToArray();
            run.Observations["rejectedIds"] = offline.Queue.Rejected
                .SelectMany(edit => edit.Feature?.ObjectId is { } id ? [id] : edit.DeleteObjectIds).Order().ToArray();
            run.Observations["rowCount"] = await truth.CountAsync(Editable, "1=1", cancellationToken).ConfigureAwait(false);
            run.Observations["deletedRowCount"] = await truth
                .CountAsync(Editable, $"objectid IN ({string.Join(',', deleted)})", cancellationToken).ConfigureAwait(false);
        });

    public static Task FollowServerDeletesAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("round trip", async () =>
        {
            using var offline = Open(run, PublishedLayer.Replica);
            await offline.DownloadAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["downloadedCount"] = offline.Local.Ids.Count;
            run.Observations["downloadedIdsSha256"] = IdHash.OfNumbers(offline.Local.Ids);
            await run.Environment.EditOnServerAsync(cancellationToken).ConfigureAwait(false);
            await offline.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["localCount"] = offline.Local.Ids.Count;
            run.Observations["localIdsSha256"] = IdHash.OfNumbers(offline.Local.Ids);
            run.Observations["localRowsSha256"] = offline.Local.RowsHash;
        });

    public static Task KeepUnsentEditsVisibleAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("synchronize", async () =>
        {
            const string edited = "local-edit";
            var ids = Enumerable.Range(0, 60).Select(position => 727000101L + position).ToArray();
            using var offline = Open(run, PublishedLayer.Replica);
            await offline.DownloadAsync(cancellationToken).ConfigureAwait(false);
            await EditLocallyAsync(offline, ids, edited, cancellationToken).ConfigureAwait(false);
            var (reads, olderValues) = (0, 0);
            offline.Progressed = () =>
            {
                reads += ids.Length;
                olderValues += ids.Count(id => offline.Local.Status(id) != edited);
            };
            var isComplete = false;
            for (var attempt = 0; attempt < 5 && !isComplete; attempt++)
            {
                isComplete = (await offline.SynchronizeAsync(cancellationToken).ConfigureAwait(false)).Succeeded;
            }

            run.Observations["localReadCount"] = reads;
            run.Observations["olderValueCount"] = olderValues;
            run.Observations["pendingAtCompletion"] = offline.Queue.UnsentCount;
            run.Observations["serverEditedCount"] = await run.Environment.Truth
                .CountAsync(Replica, $"status = '{edited}'", cancellationToken).ConfigureAwait(false);
        });

    public static Task RecoverFromOutageAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("outage", async () =>
        {
            const string edited = "outage-edit";
            var ids = Enumerable.Range(0, 10).Select(position => 727000201L + position).ToArray();
            using var offline = new OfflineLayer(run.Clients, PublishedLayer.Replica, new OfflineSettings());
            await offline.DownloadAsync(cancellationToken).ConfigureAwait(false);
            await EditLocallyAsync(offline, ids, edited, cancellationToken).ConfigureAwait(false);
            await run.Traffic.ArmAsync(new { kind = "refuse", times = "until-cleared" }, cancellationToken).ConfigureAwait(false);
            await offline.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["refusedConnectionCount"] = await run.Traffic.CountFaultsAsync("refuse", cancellationToken).ConfigureAwait(false);
            await run.Traffic.ClearFaultsAsync(cancellationToken).ConfigureAwait(false);
            await run.Traffic.ArmAsync(new { kind = "respond", status = 401 }, cancellationToken).ConfigureAwait(false);
            var serverRows = await run.Environment.Truth
                .CountAsync(Replica, $"status = '{edited}'", cancellationToken).ConfigureAwait(false);
            run.Observations["serverEditedCount"] = serverRows;
            run.Observations["appliedEditCount"] = serverRows;
            run.Observations["unreportedFailureCount"] = ids.Length - offline.Queue.UnsentCount - serverRows - offline.Queue.Rejected.Count;
            run.Observations["backgroundRunCount"] = 0;
            run.Observations["unauthorizedReplyCount"] = await run.Traffic.CountFaultsAsync("respond", cancellationToken).ConfigureAwait(false);
            throw new MissingSdkCapabilityException(
                "The SDK does not synchronize on its own, so nothing is sent until the application calls it.");
        });

    public static Task ResolveConflictAsync(ScenarioRun run, CancellationToken cancellationToken)
        => run.StepAsync("conflict", async () =>
        {
            const long id = 727000001;
            using var offline = Open(run, PublishedLayer.Replica);
            await offline.DownloadAsync(cancellationToken).ConfigureAwait(false);
            await EditLocallyAsync(offline, [id], "client-edited", cancellationToken).ConfigureAwait(false);
            await run.Environment.EditOnServerAsync(cancellationToken).ConfigureAwait(false);
            await offline.SynchronizeAsync(cancellationToken).ConfigureAwait(false);
            var conflicts = await offline.ConflictsAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["conflictIds"] = conflicts.Select(conflict => conflict.LocalOperation.Feature?.ObjectId).ToArray();
            if (conflicts.Count > 0)
            {
                run.Observations["clientStatus"] = conflicts[0].LocalOperation.Feature?.Attributes["status"].GetString();
                run.Observations["serverStatus"] = conflicts[0].ServerFeature?.Attributes["status"].GetString();
            }

            await offline.ResolveAsync(
                run.Case.Text("choice") == "keep-mine" ? OfflineConflictStrategy.ClientWins : OfflineConflictStrategy.ServerWins,
                cancellationToken).ConfigureAwait(false);
            run.Observations["finalServerStatus"] = await run.Environment.Truth
                .StatusAsync(Replica, id, cancellationToken).ConfigureAwait(false);
            run.Observations["finalLocalStatus"] = offline.Local.Status(id);
        });

    private static OfflineLayer Open(ScenarioRun run, PublishedLayer layer) => new(run.Clients, layer, new OfflineSettings
    {
        EditTransport = run.Case.Transport == "grpc" ? FeatureProtocolIds.Grpc : FeatureProtocolIds.GeoServicesFeatureService
    });

    private static async Task EditLocallyAsync(
        OfflineLayer offline, IEnumerable<long> ids, string status, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
        {
            await offline.QueueStatusAsync(id, status, cancellationToken).ConfigureAwait(false);
            offline.Local.SetStatus(id, status);
        }
    }
}
