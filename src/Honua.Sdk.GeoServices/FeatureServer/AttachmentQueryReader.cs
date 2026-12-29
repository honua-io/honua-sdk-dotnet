// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.GeoServices.FeatureServer;

internal static class AttachmentQueryReader
{
    internal static IReadOnlyList<FeatureAttachmentInfo> Read(JsonElement root, FeatureAttachmentListRequest request)
    {
        var grouped = ObjectsIn(root, "attachmentGroups").SelectMany(group =>
            ObjectsIn(group, "attachmentInfos").Select(info => (Info: info, Parent: ReadParentId(group) ?? request.ObjectId)));
        var flat = ObjectsIn(root, "attachmentInfos").Select(info => (Info: info, Parent: request.ObjectId));
        var attachments = grouped.Concat(flat).Select((row, index) =>
        {
            var id = ReadInteger(Property(row.Info, "id", "attachmentId"));
            // Rows without an ID have no shared identity, even within the same parent.
            var key = (Parent: ReadParentId(row.Info) ?? row.Parent, Id: id ?? 0, UnidentifiedRow: id.HasValue ? 0 : index + 1);
            return (Key: key, row.Info);
        }).GroupBy(row => row.Key, row => row.Info);

        return attachments.Select(rows =>
        {
            // Grouped rows come first. Some servers put complementary fields only on their flat mirror.
            string? FirstText(params string[] names) =>
                rows.Select(row => ReadText(Property(row, names))).FirstOrDefault(value => value is not null);

            return new FeatureAttachmentInfo
            {
                Source = request.Source,
                ParentObjectId = rows.Key.Parent,
                AttachmentId = rows.Key.Id,
                GlobalId = FirstText("globalId"),
                Name = DownloadFileName.WithoutPath(FirstText("name")) ?? string.Empty,
                ContentType = FirstText("contentType") ?? "application/octet-stream",
                Size = rows.Select(row => ReadInteger(Property(row, "size"))).FirstOrDefault(size => size.HasValue) ?? 0,
                Keywords = FirstText("keywords"),
                Url = FirstText("url") is { } url && Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out var parsedUrl) ? parsedUrl : null,
            };
        }).ToArray();
    }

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
