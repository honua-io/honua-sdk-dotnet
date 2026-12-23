// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class UnsentEditOrder
{
    private readonly Dictionary<string, UnsentEdit> _edits = new(StringComparer.Ordinal);
    private readonly Dictionary<FeatureIdentity, SortedSet<int>> _positionsByFeature = [];

    public UnsentEditOrder(IEnumerable<OfflineChangeJournalEntry> unsentEdits)
    {
        foreach (var edit in unsentEdits)
        {
            Track(edit);
        }
    }

    public bool MustWait(OfflineChangeJournalEntry edit)
    {
        var tracked = Track(edit);
        return tracked.Features.Any(feature => _positionsByFeature[feature].Min < tracked.Position);
    }

    public void Settle(OfflineChangeJournalEntry edit)
    {
        var tracked = Track(edit);
        foreach (var feature in tracked.Features)
        {
            _positionsByFeature[feature].Remove(tracked.Position);
        }
    }

    private UnsentEdit Track(OfflineChangeJournalEntry edit)
    {
        if (!_edits.TryGetValue(edit.OperationId, out var tracked))
        {
            tracked = new UnsentEdit(_edits.Count, []);
            _edits.Add(edit.OperationId, tracked);
        }

        // The journal can replace a local identifier once the provider has assigned the real one.
        foreach (var feature in FeatureIdentity.Of(edit))
        {
            if (tracked.Features.Add(feature))
            {
                if (!_positionsByFeature.TryGetValue(feature, out var positions))
                {
                    positions = [];
                    _positionsByFeature.Add(feature, positions);
                }

                positions.Add(tracked.Position);
            }
        }

        return tracked;
    }

    private sealed record UnsentEdit(int Position, HashSet<FeatureIdentity> Features);
}
