using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.SharedScenarios.Tests.Offline;

/// <summary>The edits an application has queued, in order, with their state.</summary>
internal sealed class EditQueue : IOfflineChangeJournal, IOfflineConflictStore
{
    private readonly List<OfflineChangeJournalEntry> _unsent = [];
    private readonly HashSet<string> _held = [];
    private readonly Dictionary<string, DateTimeOffset> _retryAfter = [];
    private readonly Dictionary<string, OfflineConflictEnvelope> _conflicts = [];
    private bool _hasOpenBatch;

    public Action BatchSent { get; set; } = () => { };

    public List<OfflineChangeJournalEntry> Rejected { get; } = [];

    public int UnsentCount => _unsent.Count;

    public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
    {
        _unsent.Add(entry);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
        string packageId, int maxCount, CancellationToken cancellationToken = default)
    {
        if (_hasOpenBatch)
        {
            BatchSent();
        }

        var ready = _unsent.Where(entry => !IsHeld(entry.OperationId)).Take(maxCount).ToArray();
        _held.UnionWith(ready.Select(entry => entry.OperationId));
        _hasOpenBatch = ready.Length > 0;
        return Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(ready);
    }

    public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
        string packageId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(_unsent.ToArray());

    public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
        => RemoveAsync(operationId);

    public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
    {
        _held.Remove(operationId);
        return Task.CompletedTask;
    }

    public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        var position = _unsent.FindIndex(entry => entry.OperationId == checkpoint.OperationId);
        _unsent[position] = _unsent[position] with { AttemptCount = checkpoint.AttemptCount };
        _retryAfter[checkpoint.OperationId] = checkpoint.RetryAfterUtc ?? DateTimeOffset.MinValue;
        _held.Remove(checkpoint.OperationId);
        return Task.CompletedTask;
    }

    public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
    {
        Rejected.Add(_unsent.Single(entry => entry.OperationId == operationId));
        return RemoveAsync(operationId);
    }

    public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
        => SaveConflictAsync(conflict, cancellationToken);

    public Task SaveConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
    {
        _conflicts[conflict.OperationId] = conflict;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OfflineConflictEnvelope>> ListConflictsAsync(
        string packageId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<OfflineConflictEnvelope>>(_conflicts.Values.ToArray());

    public Task ResolveConflictAsync(string operationId, CancellationToken cancellationToken = default)
    {
        _conflicts.Remove(operationId);
        return Task.CompletedTask;
    }

    private Task RemoveAsync(string operationId)
    {
        _unsent.RemoveAll(entry => entry.OperationId == operationId);
        return Task.CompletedTask;
    }

    private bool IsHeld(string operationId)
        => _held.Contains(operationId) || _conflicts.ContainsKey(operationId)
            || (_retryAfter.TryGetValue(operationId, out var retryAfter) && retryAfter > DateTimeOffset.UtcNow);
}
