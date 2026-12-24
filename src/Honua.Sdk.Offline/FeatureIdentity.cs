// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Globalization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal readonly record struct FeatureIdentity(string SourceId, string Value)
{
    private static readonly FrozenSet<string> ObjectIdFields = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "OBJECTID", "FID");

    public static HashSet<FeatureIdentity> Of(OfflineChangeJournalEntry edit) => Of(edit, objectIdField: null);

    public static HashSet<FeatureIdentity> Of(OfflineChangeJournalEntry edit, string? objectIdField)
    {
        IEnumerable<string?> ids =
        [
            edit.Feature?.Id,
            FormatObjectId(edit.Feature?.ObjectId),
            FindObjectIdAttribute(edit, objectIdField),
            .. edit.DeleteIds,
            .. edit.DeleteObjectIds.Select(id => FormatObjectId(id)),
        ];
        return Create(edit.SourceId, edit.Source.TypeName, ids);
    }

    public static HashSet<FeatureIdentity> Of(OfflineChangeJournalEntry edit, string? id, long? objectId)
        => Create(edit.SourceId, edit.Source.TypeName, [id, FormatObjectId(objectId)]);

    public static HashSet<FeatureIdentity> Of(OfflineSourceDescriptor source, FeatureRecord feature, string? objectIdField)
    {
        var objectId = objectIdField is not null && feature.Attributes.TryGetValue(objectIdField, out var value)
            ? value.ToString()
            : null;
        return Create(source.SourceId, source.Source.Locator.TypeName, [feature.Id, objectId]);
    }

    public static HashSet<FeatureIdentity> Of(OfflineSourceDescriptor source, OfflineFeatureKey stored)
        => Create(source.SourceId, source.Source.Locator.TypeName, [stored.Id, FormatObjectId(stored.ObjectId)]);

    // A GeoServices REST update can name its feature by the object ID attribute alone. In an add, the attribute can be a copy.
    public static string? FindObjectIdAttribute(OfflineChangeJournalEntry edit, string? objectIdField = null)
        => edit is { OperationKind: OfflineEditOperationKind.Update, Feature: { ObjectId: null } feature } && string.IsNullOrWhiteSpace(feature.Id)
            ? feature.Attributes
                .Where(attribute => ObjectIdFields.Contains(attribute.Key) || string.Equals(attribute.Key, objectIdField, StringComparison.OrdinalIgnoreCase))
                .Select(static attribute => attribute.Value.ToString())
                .FirstOrDefault()
            : null;

    public static string NormalizeObjectId(string id)
        => long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId)
            ? objectId.ToString(CultureInfo.InvariantCulture)
            : id;

    private static HashSet<FeatureIdentity> Create(string sourceId, string? typeName, IEnumerable<string?> ids)
        => ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => new FeatureIdentity(sourceId, NormalizeObjectId(WfsResourceId.RemoveTypePrefix(id!, typeName))))
            .ToHashSet();

    private static string? FormatObjectId(long? objectId) => objectId?.ToString(CultureInfo.InvariantCulture);
}
