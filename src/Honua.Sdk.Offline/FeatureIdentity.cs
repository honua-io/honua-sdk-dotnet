// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

internal readonly record struct FeatureIdentity(string SourceId, string Value)
{
    public static HashSet<FeatureIdentity> Of(OfflineChangeJournalEntry edit)
    {
        IEnumerable<string?> ids =
        [
            edit.Feature?.Id,
            FormatObjectId(edit.Feature?.ObjectId),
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

    public static string NormalizeObjectId(string id)
        => long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var objectId)
            ? objectId.ToString(CultureInfo.InvariantCulture)
            : id;

    private static HashSet<FeatureIdentity> Create(string sourceId, string? typeName, IEnumerable<string?> ids)
        => ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => new FeatureIdentity(sourceId, NormalizeObjectId(RemoveTypePrefix(id!, typeName))))
            .ToHashSet();

    // WFS resource identifiers are "<namespace prefix>.<type>.<object ID>", or "<type>.<object ID>" on some servers.
    private static string RemoveTypePrefix(string id, string? typeName)
    {
        if (string.IsNullOrEmpty(typeName))
        {
            return id;
        }

        string[] prefixes = [$"{typeName.Replace(':', '.')}.", $"{typeName.Split(':')[^1]}."];
        var prefix = prefixes.FirstOrDefault(candidate => id.StartsWith(candidate, StringComparison.Ordinal));
        return prefix is null ? id : id[prefix.Length..];
    }

    private static string? FormatObjectId(long? objectId) => objectId?.ToString(CultureInfo.InvariantCulture);
}
