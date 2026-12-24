// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests.Histories;

internal enum EditState
{
    Pending,
    Claimed,
    InConflict,
    Uploaded,
    Dropped,
    Failed,
}

/// <summary>One local edit with everything that happened to it.</summary>
internal sealed class DeviceEdit(OfflineChangeJournalEntry entry)
{
    public OfflineChangeJournalEntry Entry { get; set; } = entry;

    public EditState State { get; set; }

    public OfflineConflictEnvelope? Conflict { get; set; }

    public string? FailureReason { get; set; }

    public bool IsUnsent => State is EditState.Pending or EditState.Claimed or EditState.InConflict;

    public string Name => HistoryDevice.NameOf(Entry.Feature, Entry.DeleteIds);

    public string FeatureId => Entry.Feature?.Id ?? Entry.DeleteIds[0];
}

/// <summary>The rows and the journal of a device, which keep their content when the device stops.</summary>
internal sealed class HistoryDevice(string packageId, SourceDescriptor source)
    : IOfflineFeatureStore, IOfflineChangeJournal, IOfflineSyncCheckpointStore, IOfflineSyncStateStore
{
    private readonly SortedDictionary<string, (HistoryRow Row, string? RefreshId)> _rows = new(StringComparer.Ordinal);
    private readonly List<DeviceEdit> _edits = [];
    private int? _callsUntilStop;

    public bool IsStopped { get; private set; }

    public IReadOnlyList<DeviceEdit> Edits => _edits;

    public IEnumerable<DeviceEdit> Unsent => _edits.Where(edit => edit.IsUnsent);

    public IEnumerable<DeviceEdit> Failed => _edits.Where(edit => edit.State == EditState.Failed);

    public IReadOnlyDictionary<string, HistoryRow> Rows => _rows.ToDictionary(row => row.Key, row => row.Value.Row);

    public OfflineSyncState? PackageState { get; private set; }

    public static string NameOf(FeatureEditFeature? feature, IReadOnlyList<string> deleteIds)
        => feature?.Attributes.Values.First().GetString() ?? $"delete {deleteIds[0]}";

    public static string IdOf(FeatureEditResult added)
        => added.ObjectId?.ToString(CultureInfo.InvariantCulture) ?? added.Id!;

    /// <summary>Stops the device between two calls to its storage. Every later call fails until it restarts.</summary>
    public void StopAfter(int calls) => _callsUntilStop = calls;

    public void Restart()
    {
        _callsUntilStop = null;
        IsStopped = false;
        foreach (var edit in _edits.Where(edit => edit.State == EditState.Claimed))
        {
            edit.State = EditState.Pending;
        }
    }

    public void Add(string name)
    {
        var id = (-1 - _edits.Count).ToString(CultureInfo.InvariantCulture);
        var row = new HistoryRow(name, "new");
        _rows[id] = (row, null);
        Queue(OfflineEditOperationKind.Add, entry => entry with
        {
            Feature = new FeatureEditFeature { Id = id, Attributes = ToFeature(id, row).Attributes },
        });
    }

    public void Update(string id, string field, string value)
    {
        var versions = VersionsOf(id);
        _rows[id] = (_rows[id].Row.With(field, value), _rows[id].RefreshId);
        Queue(OfflineEditOperationKind.Update, entry => entry with
        {
            Feature = new FeatureEditFeature { Id = id, Attributes = new Dictionary<string, JsonElement> { [field] = Json(value) } },
            BaseFeatures = versions,
        });
    }

    public void Delete(string id)
    {
        var versions = VersionsOf(id);
        _rows.Remove(id);
        Queue(OfflineEditOperationKind.Delete, entry => entry with { DeleteIds = [id], BaseFeatures = versions });
    }

    /// <summary>Sends the edit of a conflict or a failure again, with the server's version of a conflict as its new base, or drops it.</summary>
    public void Resolve(DeviceEdit edit, bool keepLocal)
    {
        edit.State = keepLocal ? EditState.Pending : EditState.Dropped;
        if (keepLocal && edit.Conflict?.ServerFeature is { } current)
        {
            edit.Entry = edit.Entry with { BaseFeatures = [.. edit.Entry.BaseFeatures, current] };
        }

        edit.Conflict = null;
    }

    public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("A history queues edits together with their rows.");

    public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
        string packageId, int maxCount, CancellationToken cancellationToken = default)
    {
        Enter();
        var claimed = _edits.Where(edit => edit.State == EditState.Pending).Take(maxCount).ToArray();
        foreach (var edit in claimed)
        {
            edit.State = EditState.Claimed;
        }

        return Entries(claimed);
    }

    public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(string packageId, CancellationToken cancellationToken = default)
    {
        Enter();
        return Entries(Unsent);
    }

    public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit.State = EditState.Dropped);

    public Task MarkUploadedAsync(string operationId, FeatureEditResponse response, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit =>
        {
            edit.State = EditState.Uploaded;
            if (response.AddResults is [{ } added])
            {
                ReplaceLocalId(edit.FeatureId, IdOf(added));
            }
        });

    public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit.State = EditState.Pending);

    public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
        => ChangeAsync(checkpoint.OperationId, edit =>
        {
            edit.State = EditState.Pending;
            edit.Entry = edit.Entry with { AttemptCount = checkpoint.AttemptCount };
        });

    public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit.Entry = edit.Entry with { Delivery = delivery });

    public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit =>
        {
            edit.State = EditState.Failed;
            edit.FailureReason = reason;
        });

    public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(string packageId, CancellationToken cancellationToken = default)
    {
        Enter();
        return Task.FromResult<IReadOnlyList<OfflineFailedEdit>>(
            Failed.Select(edit => new OfflineFailedEdit { Edit = edit.Entry, Reason = edit.FailureReason! }).ToArray());
    }

    public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit =>
        {
            edit.State = EditState.Pending;
            edit.Entry = edit.Entry with { AttemptCount = 0 };
        });

    public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit.State = EditState.Dropped);

    public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
        => ChangeAsync(conflict.OperationId, edit =>
        {
            edit.State = EditState.InConflict;
            edit.Conflict = conflict;
        });

    public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
    {
        Enter();
        foreach (var feature in page.Result.Features)
        {
            _rows[feature.Id!] = (HistoryRow.From(feature), page.RefreshId);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
        string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
    {
        Enter();
        return Task.FromResult<IReadOnlyList<OfflineFeatureKey>>(
            _rows.Where(row => row.Value.RefreshId != refreshId).Select(row => new OfflineFeatureKey { Id = row.Key }).ToArray());
    }

    public Task DeleteFeaturesAsync(
        string packageId,
        string sourceId,
        IReadOnlyList<string> featureIds,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default)
    {
        Enter();
        foreach (var id in featureIds)
        {
            _rows.Remove(id);
        }

        return Task.CompletedTask;
    }

    public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
        string packageId, string sourceId, CancellationToken cancellationToken = default)
        => Task.FromResult<OfflineSyncCheckpoint?>(null);

    public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        Enter();
        return Task.CompletedTask;
    }

    public Task<OfflineSyncState?> GetStateAsync(
        string packageId, string? sourceId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(sourceId is null ? PackageState : null);

    public Task SaveStateAsync(OfflineSyncState state, CancellationToken cancellationToken = default)
    {
        Enter();
        PackageState = state.SourceId is null ? state : PackageState;
        return Task.CompletedTask;
    }

    private static Task<IReadOnlyList<OfflineChangeJournalEntry>> Entries(IEnumerable<DeviceEdit> edits)
        => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(edits.Select(edit => edit.Entry).ToArray());

    private static JsonElement Json(string? value) => JsonSerializer.SerializeToElement(value);

    private static FeatureRecord ToFeature(string id, HistoryRow row) => new()
    {
        Id = id,
        Attributes = new Dictionary<string, JsonElement>
        {
            [HistoryRow.NameField] = Json(row.Name),
            [HistoryRow.StatusField] = Json(row.Status),
        },
    };

    // An earlier edit that is unsent or failed is not on the server, so the server can still have any version since the last download.
    private FeatureRecord[] VersionsOf(string id)
        => [.. Unsent.Concat(Failed).Where(edit => edit.FeatureId == id).SelectMany(edit => edit.Entry.BaseFeatures), ToFeature(id, _rows[id].Row)];

    private void Queue(OfflineEditOperationKind kind, Func<OfflineChangeJournalEntry, OfflineChangeJournalEntry> describe)
        => _edits.Add(new DeviceEdit(describe(new OfflineChangeJournalEntry
        {
            OperationId = $"edit-{_edits.Count}",
            PackageId = packageId,
            SourceId = source.Id,
            Source = source.ToFeatureSource(),
            OperationKind = kind,
        })));

    private void ReplaceLocalId(string localId, string assignedId)
    {
        // A pull can have stored the feature already, and the local row, or its absence, is newer.
        _rows.Remove(assignedId);
        if (_rows.Remove(localId, out var row))
        {
            _rows[assignedId] = row;
        }

        foreach (var edit in _edits.Where(edit => edit.FeatureId == localId))
        {
            edit.Entry = edit.Entry with
            {
                Feature = edit.Entry.Feature is { } feature ? feature with { Id = assignedId } : null,
                DeleteIds = edit.Entry.DeleteIds.Select(_ => assignedId).ToArray(),
                BaseFeatures = edit.Entry.BaseFeatures.Select(version => version with { Id = assignedId }).ToArray(),
            };
        }
    }

    private Task ChangeAsync(string operationId, Action<DeviceEdit> change)
    {
        Enter();
        change(_edits.Single(edit => edit.Entry.OperationId == operationId));
        return Task.CompletedTask;
    }

    private void Enter()
    {
        IsStopped |= _callsUntilStop is 0;
        _callsUntilStop--;
        if (IsStopped)
        {
            throw new InvalidOperationException("The device stopped.");
        }
    }
}
