// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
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
            .. FindObjectIdAttributes(edit, objectIdField).Concat(FindLocalIdAttributes(edit)).Select(id => FormatObjectId(id)),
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

    // A GeoServices REST update can name its feature by the object ID attribute alone.
    // Without the name of the object ID field, two attributes can disagree. The caller then gets both values.
    public static long[] FindObjectIdAttributes(OfflineChangeJournalEntry edit, string? objectIdField = null)
    {
        if (edit.OperationKind != OfflineEditOperationKind.Update || edit.Feature is not { } feature || HasId(feature))
        {
            return [];
        }

        var named = ReadIds(feature, attribute => IsNamed(attribute, objectIdField));
        return named.Length > 0 ? named : ReadIds(feature, ObjectIdFields.Contains);
    }

    // The order of the edits considers only the usual field names, so an update cannot be named by another field.
    public static OfflineChangeJournalEntry NameByObjectId(OfflineChangeJournalEntry edit, string? objectIdField)
    {
        if (objectIdField is null || !ObjectIdFields.Contains(objectIdField) || FindObjectIdAttributes(edit).Length == 0)
        {
            return edit;
        }

        var feature = edit.Feature!;
        return ReadIds(feature, attribute => IsNamed(attribute, objectIdField)) is [var objectId]
            ? edit with
            {
                Feature = feature with
                {
                    ObjectId = objectId,
                    Attributes = feature.Attributes.Where(attribute => !IsNamed(attribute.Key, objectIdField)).ToDictionary(),
                },
            }
            : edit;
    }

    // The attribute of an added feature can be a copy of a server ID, which is never negative.
    private static long[] FindLocalIdAttributes(OfflineChangeJournalEntry edit)
        => edit.OperationKind == OfflineEditOperationKind.Add && edit.Feature is { } feature && !HasId(feature)
            ? ReadIds(feature, ObjectIdFields.Contains).Where(long.IsNegative).ToArray()
            : [];

    public static bool HasId(FeatureEditFeature feature) => feature.ObjectId is not null || !string.IsNullOrWhiteSpace(feature.Id);

    private static bool IsNamed(string attribute, string? field) => string.Equals(attribute, field, StringComparison.OrdinalIgnoreCase);

    private static long[] ReadIds(FeatureEditFeature feature, Func<string, bool> isObjectIdField)
        => feature.Attributes
            .Where(attribute => isObjectIdField(attribute.Key))
            .Select(static attribute => ReadId(attribute.Value))
            .OfType<long>()
            .Distinct()
            .ToArray();

    private static long? ReadId(JsonElement value)
        => decimal.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && decimal.IsInteger(number) && number is >= long.MinValue and <= long.MaxValue
                ? (long)number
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
