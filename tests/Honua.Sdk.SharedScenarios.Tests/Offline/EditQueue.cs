using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.SharedScenarios.Tests.Offline;

internal enum QueuedEditState
{
    Unsent,
    InConflict,
    Rejected,
    Done
}

/// <summary>The edits an application has queued in a file on the device, in order, with their state.</summary>
internal sealed class EditQueue : IOfflineChangeJournal, IOfflineConflictStore
{
    private readonly ChangeLog<QueuedEdit> _file;
    private readonly TimeProvider _clock;
    private readonly List<QueuedEdit> _edits = [];
    private readonly HashSet<string> _claimed = [];
    private bool _hasOpenBatch;

    public EditQueue(string path, TimeProvider clock)
    {
        _file = new ChangeLog<QueuedEdit>(path);
        _clock = clock;
        foreach (var edit in _file.ReadAll())
        {
            Apply(edit);
        }
    }

    public Action BatchSent { get; set; } = () => { };

    public IReadOnlyList<OfflineChangeJournalEntry> Rejected => EntriesOf(edit => edit.State == QueuedEditState.Rejected);

    public int UnsentCount => _edits.Count(edit => edit.IsUnsent);

    public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
        => SaveAsync(new QueuedEdit(entry));

    public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
        string packageId, int maxCount, CancellationToken cancellationToken = default)
    {
        if (_hasOpenBatch)
        {
            BatchSent();
        }

        var ready = EntriesOf(IsReady).Take(maxCount).ToArray();
        _claimed.UnionWith(ready.Select(entry => entry.OperationId));
        _hasOpenBatch = ready.Length > 0;
        return Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(ready);
    }

    public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
        string packageId, CancellationToken cancellationToken = default)
        => Task.FromResult(EntriesOf(edit => edit.IsUnsent));

    public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit with { State = QueuedEditState.Done });

    public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit with { State = QueuedEditState.Unsent, Conflict = null });

    public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
        => ChangeAsync(checkpoint.OperationId, edit => edit with
        {
            Entry = edit.Entry with { AttemptCount = checkpoint.AttemptCount },
            RetryAfter = checkpoint.RetryAfterUtc
        });

    public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit with { Entry = edit.Entry with { Delivery = delivery } });

    public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit with { State = QueuedEditState.Rejected, Reason = reason });

    public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(string packageId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<OfflineFailedEdit>>(_edits
            .Where(edit => edit.State == QueuedEditState.Rejected)
            .Select(edit => new OfflineFailedEdit { Edit = edit.Entry, Reason = edit.Reason! })
            .ToArray());

    public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => new QueuedEdit(edit.Entry with { AttemptCount = 0 }));

    public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
        => ChangeAsync(operationId, edit => edit with { State = QueuedEditState.Done });

    public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
        => SaveConflictAsync(conflict, cancellationToken);

    public Task SaveConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
        => ChangeAsync(conflict.OperationId, edit => edit with { State = QueuedEditState.InConflict, Conflict = conflict });

    public Task<IReadOnlyList<OfflineConflictEnvelope>> ListConflictsAsync(
        string packageId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<OfflineConflictEnvelope>>(_edits.Select(edit => edit.Conflict).OfType<OfflineConflictEnvelope>().ToArray());

    public Task ResolveConflictAsync(string operationId, CancellationToken cancellationToken = default)
        => MarkPendingAsync(operationId, cancellationToken);

    private IReadOnlyList<OfflineChangeJournalEntry> EntriesOf(Func<QueuedEdit, bool> isWanted)
        => _edits.Where(isWanted).Select(edit => edit.Entry).ToArray();

    private bool IsReady(QueuedEdit edit)
        => edit.State == QueuedEditState.Unsent
            && !_claimed.Contains(edit.Entry.OperationId)
            && !(edit.RetryAfter > _clock.GetUtcNow());

    private Task ChangeAsync(string operationId, Func<QueuedEdit, QueuedEdit> change)
        => SaveAsync(change(_edits.Single(edit => edit.Entry.OperationId == operationId)));

    private Task SaveAsync(QueuedEdit edit)
    {
        _file.Append(edit);
        Apply(edit);
        return Task.CompletedTask;
    }

    private void Apply(QueuedEdit edit)
    {
        _claimed.Remove(edit.Entry.OperationId);
        var position = _edits.FindIndex(existing => existing.Entry.OperationId == edit.Entry.OperationId);
        if (position < 0)
        {
            _edits.Add(edit);
        }
        else
        {
            _edits[position] = edit;
        }
    }

    private sealed record QueuedEdit(OfflineChangeJournalEntry Entry)
    {
        public QueuedEditState State { get; init; }

        public DateTimeOffset? RetryAfter { get; init; }

        public OfflineConflictEnvelope? Conflict { get; init; }

        public string? Reason { get; init; }

        public bool IsUnsent => State is QueuedEditState.Unsent or QueuedEditState.InConflict;
    }
}
