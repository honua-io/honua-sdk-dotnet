// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class OfflinePushRun(int batchSize, IReadOnlyDictionary<string, string> sourceProtocols)
{
    private const int ConsecutiveOutageLimit = 50;

    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _finished = new(StringComparer.Ordinal);
    private readonly HashSet<string> _openClaims = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _consecutiveOutages = new(StringComparer.Ordinal);
    private readonly List<OfflineSyncFailure> _failures = [];
    private readonly HashSet<string> _postponed = new(StringComparer.Ordinal);
    private readonly HashSet<FeatureIdentity> _postponedFeatures = [];
    private bool _sendsPostponed;
    private UnsentEditOrder _order = new([]);
    private AssignedFeatureIds _assignedIds = new();
    private int _repeatedEdits;
    private int _succeeded;
    private int _conflicts;
    private int _retryableFailures;
    private int _fatalFailures;

    public Dictionary<FeatureSource, string?> ObjectIdFields { get; } = [];

    // A journal can return deferred edits again, so they must not use up the batch.
    public int ClaimSize => (int)Math.Min(
        int.MaxValue, (long)batchSize + (_sendsPostponed ? _seen.Count + _postponed.Count : _repeatedEdits));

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
        if (_seen.Contains(edit.OperationId) || (!_sendsPostponed && _postponed.Contains(edit.OperationId)))
        {
            _repeatedEdits++;
            return false;
        }

        if (MustBePostponed(edit))
        {
            _postponed.Add(edit.OperationId);
            return false;
        }

        _seen.Add(edit.OperationId);
        return !IsUnavailable(edit.SourceId) && !_order.MustWait(edit);
    }

    // A later edit of the same feature must not overtake a postponed one.
    private bool MustBePostponed(OfflineChangeJournalEntry edit)
    {
        var features = FeatureIdentity.Of(edit);
        if (_sendsPostponed || (edit.Delivery.LastUnansweredUtc is null && !_postponedFeatures.Overlaps(features)))
        {
            return false;
        }

        _postponedFeatures.UnionWith(features);
        return true;
    }

    public bool TryStartPostponed() => _sendsPostponed = _postponed.Count > 0;

    public static IEnumerable<OfflineChangeJournalEntry> OrderByLastTry(IReadOnlyList<OfflineChangeJournalEntry> edits)
    {
        var lastTries = new Dictionary<FeatureIdentity, DateTimeOffset>();
        var turns = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var edit in edits)
        {
            var features = FeatureIdentity.Of(edit);
            var turn = features.Select(feature => lastTries.GetValueOrDefault(feature))
                .Append(edit.Delivery.LastUnansweredUtc ?? default)
                .Max();
            turns[edit.OperationId] = turn;
            foreach (var feature in features)
            {
                lastTries[feature] = turn;
            }
        }

        return edits.OrderBy(edit => turns[edit.OperationId]).ToArray();
    }

    public bool MayHaveMore(IReadOnlyList<OfflineChangeJournalEntry> claimed, int claimSize)
        => claimed.Count >= claimSize || claimed.Count > _repeatedEdits;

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

        _consecutiveOutages[edit.SourceId] = outcome.SuggestsOutage ? _consecutiveOutages.GetValueOrDefault(edit.SourceId) + 1 : 0;
    }

    private bool IsUnavailable(string sourceId) => _consecutiveOutages.GetValueOrDefault(sourceId) >= ConsecutiveOutageLimit;

    public OfflinePushResult ToResult(string packageId, int pendingChangeCount, int failedChangeCount) => new()
    {
        PackageId = packageId,
        Loaded = _seen.Count,
        Succeeded = _succeeded,
        Conflicts = _conflicts,
        RetryableFailures = _retryableFailures,
        FatalFailures = _fatalFailures,
        PendingChangeCount = pendingChangeCount,
        FailedChangeCount = failedChangeCount,
        Failures = _failures,
    };
}
