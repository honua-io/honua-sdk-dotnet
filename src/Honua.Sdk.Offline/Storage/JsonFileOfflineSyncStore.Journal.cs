// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Storage;

public sealed partial class JsonFileOfflineSyncStore
{
    /// <summary>Enqueues a local edit operation durably in the change journal.</summary>
    public async Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await MutateAsync(state =>
        {
            if (state.Journal.Any(r => string.Equals(r.Entry.OperationId, entry.OperationId, StringComparison.Ordinal)))
            {
                return;
            }

            state.Journal.Add(new PersistedJournalRecord { Entry = entry, Status = PersistedJournalStatus.Pending });
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Claims up to <paramref name="maxCount"/> edits ready to send, oldest first.</summary>
    public async Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
        string packageId,
        int maxCount,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCount);
        if (maxCount == 0)
        {
            return [];
        }

        var now = DateTimeOffset.UtcNow;
        List<OfflineChangeJournalEntry> claimed = [];
        await MutateAsync(state =>
        {
            foreach (var record in state.Journal)
            {
                if (claimed.Count >= maxCount)
                {
                    break;
                }

                if (IsClaimable(record, packageId, now))
                {
                    record.Status = PersistedJournalStatus.Claimed;
                    claimed.Add(record.Entry);
                }
            }
        }, cancellationToken).ConfigureAwait(false);
        return claimed;
    }

    /// <summary>Lists all unsent edits for <paramref name="packageId"/> without claiming them.</summary>
    public async Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
        string packageId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        return await ReadAsync(state => state.Journal
            .Where(r => string.Equals(r.Entry.PackageId, packageId, StringComparison.Ordinal)
                && r.Status is PersistedJournalStatus.Pending
                    or PersistedJournalStatus.Claimed
                    or PersistedJournalStatus.Retry
                    or PersistedJournalStatus.Conflict)
            .Select(static r => r.Entry)
            .ToArray(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Marks an edit as uploaded successfully.</summary>
    public async Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        await MutateAsync(state =>
        {
            if (FindJournal(state, operationId) is { } record)
            {
                record.Status = PersistedJournalStatus.Succeeded;
                record.RetryAfterUtc = null;
                record.FailureReason = null;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Marks an edit uploaded and rewrites local IDs in later edits when the server assigns new IDs.</summary>
    public async Task MarkUploadedAsync(
        string operationId,
        FeatureEditResponse response,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        ArgumentNullException.ThrowIfNull(response);
        await MutateAsync(state => ApplyUploadResult(state, operationId, response), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns a claimed or conflicted edit to pending while keeping its attempt count and retry window.</summary>
    public async Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        await MutateAsync(state =>
        {
            if (FindJournal(state, operationId) is { } record
                && record.Status is PersistedJournalStatus.Claimed or PersistedJournalStatus.Conflict)
            {
                record.Status = record.RetryAfterUtc is not null
                    ? PersistedJournalStatus.Retry
                    : PersistedJournalStatus.Pending;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stores delivery tracking metadata on an edit without changing its state.</summary>
    public async Task StoreDeliveryAsync(
        string operationId,
        OfflineEditDelivery delivery,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        ArgumentNullException.ThrowIfNull(delivery);
        await MutateAsync(state =>
        {
            if (FindJournal(state, operationId) is { } record)
            {
                record.Entry = record.Entry with { Delivery = delivery };
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Holds an edit for retry with the checkpoint's attempt count and retry timestamp.</summary>
    public async Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        await MutateAsync(state =>
        {
            if (FindJournal(state, checkpoint.OperationId) is { } record)
            {
                record.Status = PersistedJournalStatus.Retry;
                record.RetryAfterUtc = checkpoint.RetryAfterUtc;
                record.FailureReason = checkpoint.Reason;
                record.Entry = record.Entry with { AttemptCount = checkpoint.AttemptCount };
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Marks an edit as failed with its diagnostic reason.</summary>
    public async Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        await MutateAsync(state =>
        {
            if (FindJournal(state, operationId) is { } record)
            {
                record.Status = PersistedJournalStatus.Failed;
                record.FailureReason = reason ?? string.Empty;
                record.RetryAfterUtc = null;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lists all failed edits for <paramref name="packageId"/>, oldest first.</summary>
    public async Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(
        string packageId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packageId);
        return await ReadAsync(state => state.Journal
            .Where(r => string.Equals(r.Entry.PackageId, packageId, StringComparison.Ordinal)
                && r.Status == PersistedJournalStatus.Failed)
            .Select(static r => new OfflineFailedEdit { Edit = r.Entry, Reason = r.FailureReason ?? string.Empty })
            .ToArray(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns a failed edit to pending with zero attempts and no retry delay.</summary>
    public async Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        await MutateAsync(state =>
        {
            if (FindJournal(state, operationId) is { Status: PersistedJournalStatus.Failed } record)
            {
                record.Status = PersistedJournalStatus.Pending;
                record.RetryAfterUtc = null;
                record.FailureReason = null;
                record.Entry = record.Entry with { AttemptCount = 0 };
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Removes an edit from the journal without sending it.</summary>
    public async Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        await MutateAsync(state => state.Journal.RemoveAll(
            r => string.Equals(r.Entry.OperationId, operationId, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Marks an edit as conflicted and stores its conflict envelope.</summary>
    public async Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conflict);
        await MutateAsync(state =>
        {
            if (FindJournal(state, conflict.OperationId) is { } record)
            {
                record.Status = PersistedJournalStatus.Conflict;
                record.FailureReason = conflict.Reason;
            }

            UpsertConflict(state, conflict);
        }, cancellationToken).ConfigureAwait(false);
    }

    private static void ApplyUploadResult(PersistedOfflineStoreState state, string operationId, FeatureEditResponse response)
    {
        var index = state.Journal.FindIndex(r => string.Equals(r.Entry.OperationId, operationId, StringComparison.Ordinal));
        if (index < 0)
        {
            return;
        }

        var record = state.Journal[index];
        record.Status = PersistedJournalStatus.Succeeded;
        record.RetryAfterUtc = null;
        record.FailureReason = null;
        if (record.Entry.OperationKind != OfflineEditOperationKind.Add || response.AddResults is not [var added] || !added.Succeeded)
        {
            return;
        }

        var assigned = new AssignedFeatureIds();
        assigned.Record(record.Entry, added);
        for (var i = index + 1; i < state.Journal.Count; i++)
        {
            state.Journal[i].Entry = assigned.ApplyTo(state.Journal[i].Entry);
        }
    }

    private static bool IsClaimable(PersistedJournalRecord record, string packageId, DateTimeOffset now)
    {
        if (!string.Equals(record.Entry.PackageId, packageId, StringComparison.Ordinal))
        {
            return false;
        }

        if (record.Status == PersistedJournalStatus.Pending)
        {
            return true;
        }

        if (record.Status != PersistedJournalStatus.Retry)
        {
            return false;
        }

        return record.RetryAfterUtc is null || record.RetryAfterUtc <= now;
    }

    private static PersistedJournalRecord? FindJournal(PersistedOfflineStoreState state, string operationId)
        => state.Journal.FirstOrDefault(r => string.Equals(r.Entry.OperationId, operationId, StringComparison.Ordinal));
}
