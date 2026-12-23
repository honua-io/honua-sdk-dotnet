// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class OfflinePushRun(int batchSize)
{
    private const int ConsecutiveHoldLimit = 50;

    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _deferred = new(StringComparer.Ordinal);
    private readonly HashSet<string> _claimsToRelease = new(StringComparer.Ordinal);
    private readonly List<OfflineSyncFailure> _failures = [];
    private UnsentEditOrder _order = new([]);
    private int _repeatedEdits;
    private int _succeeded;
    private int _conflicts;
    private int _retryableFailures;
    private int _fatalFailures;
    private int _consecutiveHolds;

    public bool ServerIsUnavailable => _consecutiveHolds >= ConsecutiveHoldLimit;

    // A journal can return deferred edits again, so they must not use up the batch.
    public int ClaimSize => (int)Math.Min(int.MaxValue, (long)batchSize + _repeatedEdits);

    public IReadOnlyCollection<string> ClaimsToRelease => _claimsToRelease;

    public void StartBatch(IReadOnlyList<OfflineChangeJournalEntry> unsentEdits)
    {
        _order = new UnsentEditOrder(unsentEdits);
        _repeatedEdits = 0;
    }

    public bool TryStart(OfflineChangeJournalEntry edit)
    {
        if (!_seen.Add(edit.OperationId))
        {
            _repeatedEdits++;
            if (_deferred.Contains(edit.OperationId))
            {
                _claimsToRelease.Add(edit.OperationId);
            }

            return false;
        }

        if (!ServerIsUnavailable && !_order.MustWait(edit))
        {
            return true;
        }

        _deferred.Add(edit.OperationId);
        _claimsToRelease.Add(edit.OperationId);
        return false;
    }

    public bool MayHaveMore(IReadOnlyList<OfflineChangeJournalEntry> claimed, int claimSize)
        => !ServerIsUnavailable && (claimed.Count >= claimSize || claimed.Count > _repeatedEdits);

    public void Record(OfflineChangeJournalEntry edit, UploadApplicationResult outcome)
    {
        _succeeded += outcome.Succeeded;
        _conflicts += outcome.Conflicts;
        _retryableFailures += outcome.RetryableFailures;
        _fatalFailures += outcome.FatalFailures;
        _failures.AddRange(outcome.Failures);
        if (outcome.LeavesJournal)
        {
            _order.Settle(edit);
        }

        if (outcome.RetryableFailures > 0)
        {
            _deferred.Add(edit.OperationId);
            _consecutiveHolds++;
        }
        else
        {
            _consecutiveHolds = 0;
        }
    }

    public OfflinePushResult ToResult(string packageId, int pendingChangeCount) => new()
    {
        PackageId = packageId,
        Loaded = _seen.Count,
        Succeeded = _succeeded,
        Conflicts = _conflicts,
        RetryableFailures = _retryableFailures,
        FatalFailures = _fatalFailures,
        PendingChangeCount = pendingChangeCount,
        Failures = _failures,
    };
}
