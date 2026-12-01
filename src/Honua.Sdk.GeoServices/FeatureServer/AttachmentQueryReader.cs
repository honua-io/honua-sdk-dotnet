// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.GeoServices.FeatureServer;

internal static class AttachmentQueryReader
{
    internal static IReadOnlyList<FeatureAttachmentInfo> Read(JsonElement root, FeatureAttachmentListRequest request)
    {
        var attachments = new List<FeatureAttachmentInfo>();
        foreach (var group in ObjectsIn(root, "attachmentGroups"))
        {
            var parent = ReadParentId(group) ?? request.ObjectId;
            attachments.AddRange(ObjectsIn(group, "attachmentInfos").Select(info => ReadInfo(info, request.Source, parent)));
        }

        var groupedIds = attachments.Select(info => (info.ParentObjectId, info.AttachmentId)).ToHashSet();
        var flat = ObjectsIn(root, "attachmentInfos").Select(info => ReadInfo(info, request.Source, request.ObjectId));
        attachments.AddRange(flat.Where(info => !groupedIds.Contains((info.ParentObjectId, info.AttachmentId))));
        return attachments;
    }

    private static FeatureAttachmentInfo ReadInfo(JsonElement info, FeatureSource source, long parentId) => new()
    {
        Source = source,
        ParentObjectId = ReadParentId(info) ?? parentId,
        AttachmentId = ReadInteger(Property(info, "id", "attachmentId")) ?? 0,
        GlobalId = ReadText(Property(info, "globalId", "globalid")),
        Name = ReadText(Property(info, "name")) ?? string.Empty,
        ContentType = ReadText(Property(info, "contentType")) ?? "application/octet-stream",
        Size = ReadInteger(Property(info, "size")) ?? 0,
        Keywords = ReadText(Property(info, "keywords")),
        Url = ReadText(Property(info, "url")) is { } url ? new Uri(url, UriKind.RelativeOrAbsolute) : null,
    };

    private static long? ReadParentId(JsonElement info) =>
        ReadInteger(Property(info, "parentObjectId", "objectId", "objectid"));

    private static IEnumerable<JsonElement> ObjectsIn(JsonElement element, string name)
    {
        var value = Property(element, name);
        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object)
            : [];
    }

    private static JsonElement Property(JsonElement element, params ReadOnlySpan<string> names)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return default;
        }

        foreach (string name in names)
        {
            if (element.TryGetProperty(name, out var value))
            {
                return value;
            }
        }

        foreach (var property in element.EnumerateObject())
        {
            if (names.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return default;
    }

    private static long? ReadInteger(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var number) => number,
        JsonValueKind.String when long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    private static string? ReadText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String when !string.IsNullOrWhiteSpace(value.GetString()) => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null,
    };
}
