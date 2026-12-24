// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class OfflinePushRun(int batchSize, IReadOnlyDictionary<string, string> sourceProtocols)
{
    private const int ConsecutiveHoldLimit = 50;

    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _finished = new(StringComparer.Ordinal);
    private readonly HashSet<string> _openClaims = new(StringComparer.Ordinal);
    private readonly List<OfflineSyncFailure> _failures = [];
    private UnsentEditOrder _order = new([]);
    private AssignedFeatureIds _assignedIds = new();
    private int _repeatedEdits;
    private int _succeeded;
    private int _conflicts;
    private int _retryableFailures;
    private int _fatalFailures;
    private int _consecutiveHolds;

    public Dictionary<FeatureSource, string?> ObjectIdFields { get; } = [];

    public bool ServerIsUnavailable => _consecutiveHolds >= ConsecutiveHoldLimit;

    // A journal can return deferred edits again, so they must not use up the batch.
    public int ClaimSize => (int)Math.Min(int.MaxValue, (long)batchSize + _repeatedEdits);

    public IReadOnlyCollection<string> OpenClaims => _openClaims;

    public OfflineChangeJournalEntry WithProtocol(OfflineChangeJournalEntry edit)
        => string.IsNullOrWhiteSpace(edit.Source.Protocol) && sourceProtocols.TryGetValue(edit.SourceId, out var protocol)
            ? edit with { Source = edit.Source with { Protocol = protocol } }
            : edit;

    // The journal replaces local identifiers when it records an add, but this batch was claimed before that.
    public OfflineChangeJournalEntry WithServerIds(OfflineChangeJournalEntry edit) => _assignedIds.ApplyTo(edit);

    public void Claim(IReadOnlyList<OfflineChangeJournalEntry> edits)
        => _openClaims.UnionWith(edits.Select(edit => edit.OperationId).Where(id => !_finished.Contains(id)));

    public void CloseClaim(OfflineChangeJournalEntry edit) => _openClaims.Remove(edit.OperationId);

    public void StartBatch(IReadOnlyList<OfflineChangeJournalEntry> unsentEdits)
    {
        _order = new UnsentEditOrder(unsentEdits);
        _assignedIds = new AssignedFeatureIds();
        _repeatedEdits = 0;
    }

    public bool TryStart(OfflineChangeJournalEntry edit)
    {
        if (!_seen.Add(edit.OperationId))
        {
            _repeatedEdits++;
            return false;
        }

        return !ServerIsUnavailable && !_order.MustWait(edit);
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
        if (outcome.AddedFeature is { } added)
        {
            _assignedIds.Record(edit, added);
        }

        if (outcome.LeavesJournal)
        {
            _order.Settle(edit);
            _finished.Add(edit.OperationId);
        }

        _consecutiveHolds = outcome.RetryableFailures > 0 ? _consecutiveHolds + 1 : 0;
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
