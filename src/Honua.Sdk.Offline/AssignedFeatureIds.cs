// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal sealed class AssignedFeatureIds
{
    private readonly Dictionary<FeatureIdentity, FeatureEditResult> _assignedByLocalIdentity = [];

    public void Record(OfflineChangeJournalEntry add, FeatureEditResult assigned)
    {
        if (assigned.Id is null && assigned.ObjectId is null)
        {
            return;
        }

        foreach (var identity in FeatureIdentity.Of(add))
        {
            _assignedByLocalIdentity[identity] = assigned;
        }
    }

    public OfflineChangeJournalEntry ApplyTo(OfflineChangeJournalEntry edit)
    {
        if (edit.OperationKind == OfflineEditOperationKind.Add || !FeatureIdentity.Of(edit).Any(_assignedByLocalIdentity.ContainsKey))
        {
            return edit;
        }

        var deletes = edit.DeleteIds
            .Concat(edit.DeleteObjectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)))
            .Select(id => Find(edit, id))
            .OfType<FeatureEditResult>()
            .Distinct()
            .ToArray();
        return edit with
        {
            Feature = edit.Feature is { } feature
                && Find(edit, FeatureIdentity.FindObjectIdAttribute(edit) ?? feature.Id, feature.ObjectId) is { } updated
                ? feature with { Id = updated.Id, ObjectId = updated.ObjectId }
                : edit.Feature,
            BaseFeatures = edit.BaseFeatures
                .Select(version => Find(edit, version.Id) is { } assignedTo ? version with { Id = ToText(assignedTo) } : version)
                .ToArray(),
            DeleteIds =
            [
                .. edit.DeleteIds.Where(id => Find(edit, id) is null),
                .. deletes.Select(assigned => assigned.Id).OfType<string>(),
            ],
            DeleteObjectIds =
            [
                .. edit.DeleteObjectIds.Where(id => Find(edit, null, id) is null),
                .. deletes.Where(assigned => assigned.Id is null).Select(assigned => assigned.ObjectId).OfType<long>(),
            ],
        };
    }

    private static string? ToText(FeatureEditResult assigned)
        => assigned.Id ?? assigned.ObjectId?.ToString(CultureInfo.InvariantCulture);

    private FeatureEditResult? Find(OfflineChangeJournalEntry edit, string? id, long? objectId = null)
        => FeatureIdentity.Of(edit, id, objectId).Select(_assignedByLocalIdentity.GetValueOrDefault).FirstOrDefault(assigned => assigned is not null);
}
