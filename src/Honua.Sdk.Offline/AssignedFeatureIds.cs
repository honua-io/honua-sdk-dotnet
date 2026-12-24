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
            Feature = AssignTo(edit),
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

    private FeatureEditFeature? AssignTo(OfflineChangeJournalEntry edit)
    {
        if (edit.Feature is not { } feature)
        {
            return null;
        }

        if (FeatureIdentity.FindObjectIdAttributes(edit) is [var localId])
        {
            // The attribute holds the local ID, which would contradict the assigned one.
            return Find(edit, localId) is { } assigned
                ? feature with
                {
                    Id = assigned.Id,
                    ObjectId = assigned.ObjectId,
                    Attributes = feature.Attributes.Where(attribute => !FeatureIdentity.IsObjectIdField(attribute.Key)).ToDictionary(),
                }
                : feature;
        }

        return Find(edit, feature.Id, feature.ObjectId) is { } updated
            ? feature with { Id = updated.Id, ObjectId = updated.ObjectId }
            : feature;
    }

    private static string? ToText(FeatureEditResult assigned)
        => assigned.Id ?? assigned.ObjectId?.ToString(CultureInfo.InvariantCulture);

    private FeatureEditResult? Find(OfflineChangeJournalEntry edit, string? id, long? objectId = null)
        => FeatureIdentity.Of(edit, id, objectId).Select(_assignedByLocalIdentity.GetValueOrDefault).FirstOrDefault(assigned => assigned is not null);
}
