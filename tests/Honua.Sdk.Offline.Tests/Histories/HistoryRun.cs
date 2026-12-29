// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;
using Xunit.Sdk;

namespace Honua.Sdk.Offline.Tests.Histories;

/// <summary>Plays one history against a server and checks the rules of offline sync after every sync and at the end.</summary>
internal sealed class HistoryRun
{
    private const string Package = "history";
    private const int MostFinalSyncs = 10;

    private readonly History _history;
    private readonly IHistoryServer _server;
    private readonly HistoryDevice _device;
    private readonly FaultyEditClient _edits;
    private readonly HashSet<string> _changedByOthers = [];
    private readonly OfflineSyncEngine _engine;
    private readonly OfflinePackageManifest _manifest;
    private int _values;

    private HistoryRun(History history, IHistoryServer server)
    {
        _history = history;
        _server = server;
        _device = new HistoryDevice(Package, server.Source);
        _edits = new FaultyEditClient(server.EditClient) { Sending = CheckNothingIsOverwrittenAsync };
        _manifest = new OfflinePackageManifest
        {
            PackageId = Package,
            Sources = [new OfflineSourceDescriptor { SourceId = server.Source.Id, Source = server.Source }],
        };
        _engine = new OfflineSyncEngine(
            [server.QueryClient],
            [_edits],
            new OfflineSyncStores(_device, _device, _device)
            {
                StateStore = _device,
                Options = new OfflineSyncEngineOptions
                {
                    ConflictStrategy = history.Strategy,
                    RetryDelay = TimeSpan.Zero,
                    BatchSize = 2,
                },
            });
    }

    /// <summary>Plays the history and returns the rule that it broke, or null.</summary>
    public static async Task<string?> FindBrokenRuleAsync(History history, IHistoryServer server)
    {
        var run = new HistoryRun(history, server);
        try
        {
            await run.SyncAsync().ConfigureAwait(false);
            foreach (var step in history.Steps)
            {
                await run.PlayAsync(step).ConfigureAwait(false);
            }

            await run.FinishAsync().ConfigureAwait(false);
            return null;
        }
        catch (XunitException broken)
        {
            return broken.Message;
        }
    }

    /// <summary>Removes the steps that a broken history does not need, and describes what is left.</summary>
    public static async Task<string> DescribeSmallestAsync(History broken, Func<History, Task<string?>> findBrokenRule)
    {
        var smallest = await broken
            .ShrinkAsync(async shorter => await findBrokenRule(shorter).ConfigureAwait(false) is not null)
            .ConfigureAwait(false);
        return $"Smallest history: {smallest}. {await findBrokenRule(smallest).ConfigureAwait(false)}";
    }

    private Task PlayAsync(HistoryStep step)
    {
        switch (step.Kind)
        {
            case HistoryStepKind.LocalAdd:
                _device.Add(NextValue());
                return Task.CompletedTask;
            case HistoryStepKind.LocalUpdate:
                EditLocally(step.Number, id => _device.Update(id, FieldOf(step), NextValue()));
                return Task.CompletedTask;
            case HistoryStepKind.LocalDelete:
                EditLocally(step.Number, _device.Delete);
                return Task.CompletedTask;
            case HistoryStepKind.ServerUpdate:
                return EditOnServerAsync(step.Number, id => _server.UpdateAsync(id, FieldOf(step), NextValue(), CancellationToken.None));
            case HistoryStepKind.ServerDelete:
                return EditOnServerAsync(step.Number, id => _server.DeleteAsync(id, CancellationToken.None));
            case HistoryStepKind.StopDevice:
                _device.StopAfter(step.Number % 20);
                return Task.CompletedTask;
            case HistoryStepKind.Sync:
                return SyncAsync();
            case HistoryStepKind.ResolveConflicts:
                ResolveFailedEdits(retry: step.Number % 2 == 0);
                return ResolveConflictsAsync(keepLocal: step.Number % 2 == 0);
            default:
                _edits.Arm(step.Kind, editsBefore: step.Number % 3);
                return Task.CompletedTask;
        }
    }

    private string NextValue() => $"v{++_values}";

    private static string FieldOf(HistoryStep step) => step.Number % 7 < 5 ? HistoryRow.StatusField : HistoryRow.NameField;

    // A pull stores a second copy of an added feature whose receipt is missing. A user can edit only the first.
    private void EditLocally(int number, Action<string> edit)
    {
        var copies = _device.Unsent.Select(unsent => _edits.AssignedIds.GetValueOrDefault(unsent.Name)).ToHashSet();
        var ids = _device.Rows.Keys.Where(id => !copies.Contains(id)).ToArray();
        if (ids.Length > 0)
        {
            edit(ids[number % ids.Length]);
        }
    }

    private async Task EditOnServerAsync(int number, Func<string, Task> edit)
    {
        var ids = (await _server.ReadAsync(CancellationToken.None).ConfigureAwait(false)).Keys.Order(StringComparer.Ordinal).ToArray();
        if (ids.Length > 0)
        {
            _changedByOthers.Add(ids[number % ids.Length]);
            await edit(ids[number % ids.Length]).ConfigureAwait(false);
        }
    }

    // An update of a feature that is gone can only be dropped.
    private async Task ResolveConflictsAsync(bool keepLocal)
    {
        var rows = await _server.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        foreach (var edit in _device.Edits.Where(edit => edit.State == EditState.InConflict))
        {
            var isGone = edit.Entry.OperationKind == OfflineEditOperationKind.Update && !rows.ContainsKey(edit.FeatureId);
            _device.Resolve(edit, keepLocal && !isGone);
        }
    }

    // An edit that is sent after a later edit of its feature would bring back an old value.
    private void ResolveFailedEdits(bool retry)
    {
        foreach (var edit in _device.Failed.Where(edit => !retry || IsLastOfItsFeature(edit)).ToArray())
        {
            _device.Resolve(edit, keepLocal: retry);
        }
    }

    private bool IsLastOfItsFeature(DeviceEdit edit) => _device.Edits.Last(other => other.FeatureId == edit.FeatureId) == edit;

    private async Task SyncAsync()
    {
        using var cancellation = new CancellationTokenSource();
        _edits.Cancellation = cancellation;
        try
        {
            var result = await _engine.SyncAsync(_manifest, cancellation.Token).ConfigureAwait(false);
            if (!_device.IsStopped)
            {
                CheckSync(result);
            }
        }
        catch (Exception interruption) when (
            _device.IsStopped || (interruption is OperationCanceledException && cancellation.IsCancellationRequested))
        {
            Assert.True(_device.IsStopped || _device.Edits.All(edit => edit.State != EditState.Claimed), "A canceled sync keeps no claim.");
        }

        _device.Restart();
    }

    private void CheckSync(OfflineSyncRunResult result)
    {
        var unsent = _device.Unsent.ToArray();
        var failed = _device.Failed.ToArray();
        Assert.True(!result.Succeeded || unsent.Length + failed.Length == 0, "A sync that succeeds leaves no edit unsent or failed.");
        Assert.True(
            _device.PackageState?.Phase != OfflineSyncPhase.Completed || unsent.Length + failed.Length == 0,
            "The state Completed means that no edit is unsent or failed.");
        Assert.True(
            unsent.Length == 0 || result.Push.Failures.Count > 0 || unsent.Any(edit => edit.State == EditState.InConflict),
            "A sync sends every edit, or reports what stopped it.");
        Assert.True(result.Push.PendingChangeCount == unsent.Length, "The result counts the unsent edits.");
        Assert.True(result.Push.FailedChangeCount == failed.Length, "The result counts the failed edits.");
        Assert.True(_device.Edits.All(edit => edit.State != EditState.Claimed), "A finished sync keeps no claim.");
        Assert.True(unsent.All(edit => edit.Entry.AttemptCount == 0), "An outage uses up no attempt.");
        foreach (var edit in unsent)
        {
            CheckIsVisible(unsent.Last(other => other.FeatureId == edit.FeatureId));
        }

        foreach (var edit in failed.Where(IsLastOfItsFeature))
        {
            CheckIsVisible(edit);
        }
    }

    private void CheckIsVisible(DeviceEdit last)
    {
        var isStored = _device.Rows.TryGetValue(last.FeatureId, out var row);
        Assert.True(
            last.Entry.OperationKind == OfflineEditOperationKind.Delete ? !isStored : isStored && (row.Name == last.Name || row.Status == last.Name),
            $"The device shows its {last.State} edit '{last.Name}'.");
    }

    private async Task CheckNothingIsOverwrittenAsync(string name)
    {
        var edit = _device.Unsent.First(candidate => candidate.Name == name);
        var rows = await _server.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        if (_history.Strategy == OfflineConflictStrategy.ClientWins || !rows.TryGetValue(edit.FeatureId, out var current))
        {
            return;
        }

        var versions = edit.Entry.BaseFeatures.Select(HistoryRow.From).ToArray();
        var overwritesStatus = IsOverwritten(edit.Entry, HistoryRow.StatusField);
        var overwritesName = IsOverwritten(edit.Entry, HistoryRow.NameField);
        var isKnown = (!overwritesStatus || versions.Any(version => version.Status == current.Status))
            && (!overwritesName || versions.Any(version => version.Name == current.Name));
        Assert.True(isKnown, $"Edit '{name}' overwrites a server value that the device has not seen: {current}.");
    }

    private static bool IsOverwritten(OfflineChangeJournalEntry edit, string field)
        => edit.OperationKind == OfflineEditOperationKind.Delete || edit.Feature!.Attributes.ContainsKey(field);

    private async Task FinishAsync()
    {
        _edits.Disarm();
        _device.Restart();
        for (var sync = 0; sync < MostFinalSyncs && (sync == 0 || _device.Unsent.Any()); sync++)
        {
            await ResolveConflictsAsync(keepLocal: true).ConfigureAwait(false);
            await SyncAsync().ConfigureAwait(false);
        }

        Assert.True(!_device.Unsent.Any(), "Every edit reaches an end when the server is available.");
        CheckOutcomes(await _server.ReadAsync(CancellationToken.None).ConfigureAwait(false));
        ResolveFailedEdits(retry: false);
        await SyncAsync().ConfigureAwait(false);
        var rows = await _server.ReadAsync(CancellationToken.None).ConfigureAwait(false);
        Assert.True(
            rows.Count == _device.Rows.Count && rows.All(row => _device.Rows.TryGetValue(row.Key, out var local) && local == row.Value),
            $"The device has the rows of the server. Server: {Describe(rows)}. Device: {Describe(_device.Rows)}.");
        CheckLastEditsWin(rows);
    }

    private void CheckOutcomes(IReadOnlyDictionary<string, HistoryRow> serverRows)
    {
        foreach (var edit in _device.Edits)
        {
            var isExplained = edit.State switch
            {
                EditState.Uploaded => _edits.Applied.Contains(edit.Name)
                    || (edit.Entry.OperationKind == OfflineEditOperationKind.Delete && !serverRows.ContainsKey(edit.FeatureId)),
                EditState.Failed => _edits.Rejected.Contains(edit.Name) || _changedByOthers.Contains(edit.FeatureId) || AddFailed(edit),
                EditState.Dropped => _changedByOthers.Contains(edit.FeatureId)
                    || _history.Steps.Any(step => step.Kind == HistoryStepKind.ResolveConflicts),
                _ => false,
            };
            Assert.True(isExplained, $"Edit '{edit.Name}' ended as {edit.State} without a reason.");
        }

        // A feature whose delete was refused can be deleted again, and only the last delete is applied.
        var order = _device.Edits.Select(edit => edit.Name).ToArray();
        foreach (var feature in _device.Edits.GroupBy(edit => edit.FeatureId))
        {
            var applied = _edits.Applied.Where(name => feature.Any(edit => edit.Name == name)).Select(name => Array.LastIndexOf(order, name)).ToArray();
            Assert.True(applied.SequenceEqual(applied.Order()), "The server applies the edits of a feature in the order they were made.");
        }
    }

    // Nothing can be changed in a feature whose add was refused or discarded.
    private bool AddFailed(DeviceEdit edit)
        => _device.Edits.Any(other => other.FeatureId == edit.FeatureId
            && other is { State: EditState.Failed or EditState.Dropped, Entry.OperationKind: OfflineEditOperationKind.Add });

    private void CheckLastEditsWin(IReadOnlyDictionary<string, HistoryRow> rows)
    {
        foreach (var feature in _device.Edits.GroupBy(edit => edit.FeatureId).Where(feature => !_changedByOthers.Contains(feature.Key)))
        {
            if (feature.LastOrDefault(edit => edit.State == EditState.Uploaded) is not { } last)
            {
                continue;
            }

            var isStored = rows.TryGetValue(feature.Key, out var row);
            Assert.True(
                last.Entry.OperationKind == OfflineEditOperationKind.Delete ? !isStored : isStored && (row.Name == last.Name || row.Status == last.Name),
                $"The server has the last edit '{last.Name}' of feature {feature.Key}, but it has {row}.");
        }
    }

    private static string Describe(IReadOnlyDictionary<string, HistoryRow> rows)
        => string.Join("; ", rows.OrderBy(row => row.Key, StringComparer.Ordinal).Select(row => $"{row.Key}={row.Value.Name}/{row.Value.Status}"));
}
