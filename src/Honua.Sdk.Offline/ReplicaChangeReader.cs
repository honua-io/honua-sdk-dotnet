// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline;

// A server lists the changes of a layer in the layer entry, in its "features" object, or in both.
// A caller saves the new generation after a reply, so changes that cannot be read must fail the reply.
internal sealed class ReplicaChangeReader(HonuaResponseReader answers)
{
    private static readonly ChangeNames Adds = new("addFeatures", "adds", "adds");
    private static readonly ChangeNames Updates = new("updateFeatures", "updates", "updates");
    private static readonly ChangeNames Deletes = new("deleteIds", "deleteIds", "deletes");
    private static readonly ChangeNames[] Kinds = [Adds, Updates, Deletes];

    public LayerChangeSet[] Read(JsonElement root, params string[] members)
    {
        var present = members.Where(member => root.TryGetProperty(member, out _)).ToArray();
        if (present.Length == 0)
        {
            throw answers.Invalid("The server did not say which features changed.");
        }

        return present
            .SelectMany(member => ReadEntries(root.GetProperty(member)))
            .GroupBy(entry => (entry.LayerId, entry.Position), entry => entry.Element)
            .Select(entries => ReadLayer(entries.Key.LayerId, [.. entries]))
            .ToArray();
    }

    private IEnumerable<LayerEntry> ReadEntries(JsonElement list)
        => list.ValueKind switch
        {
            JsonValueKind.Null => [],
            JsonValueKind.Array => list.EnumerateArray()
                .GroupBy(element => element.GetProperty("id").GetInt32())
                .SelectMany(layer => layer.Select((element, position) => new LayerEntry(layer.Key, position, element))),
            _ => throw answers.Invalid("The server did not send the changed features as a list."),
        };

    private LayerChangeSet ReadLayer(int layerId, JsonElement[] entries)
    {
        if (entries.Any(entry => !IsKnownShape(entry) || HoldsUnreadableMember(entry)))
        {
            throw answers.Invalid($"The server sent the changes of layer {layerId} in an unknown form.");
        }

        return new LayerChangeSet
        {
            LayerId = layerId,
            AddFeaturesJson = ReadChanges(entries, Adds)?.Select(feature => feature.GetRawText()).ToArray(),
            UpdateFeaturesJson = ReadChanges(entries, Updates)?.Select(feature => feature.GetRawText()).ToArray(),
            DeleteIds = ReadChanges(entries, Deletes)?.Select(id => id.GetInt64()).ToArray(),
        };
    }

    private JsonElement[]? ReadChanges(JsonElement[] entries, ChangeNames names)
    {
        var lists = entries
            .SelectMany(entry => new[] { ReadList(entry, names.InEntry), ReadList(ReadFeatures(entry), names.InFeatures) })
            .OfType<JsonElement[]>()
            .ToArray();
        var filled = lists.Where(list => list.Length > 0).ToArray();
        if (filled.Any(list => list.Length != filled[0].Length)
            || (lists.Length == 0 && entries.Any(entry => HasCount(entry, names.Count))))
        {
            throw answers.Invalid($"The server sent an incomplete list of changes in '{names.InEntry}'.");
        }

        return filled.FirstOrDefault() ?? lists.FirstOrDefault();
    }

    private static bool IsKnownShape(JsonElement entry)
        => ReadFeatures(entry) is { } features
            ? !features.EnumerateObject().Any() || Kinds.Any(names => features.TryGetProperty(names.InFeatures, out _))
            : Kinds.Any(names => entry.TryGetProperty(names.InEntry, out _) || entry.TryGetProperty(names.Count, out _));

    private static bool HoldsUnreadableMember(JsonElement entry)
        => HoldsOther(entry, "features", JsonValueKind.Object)
            || Kinds.Any(names => HoldsOther(entry, names.InEntry, JsonValueKind.Array)
                || HoldsOther(entry, names.Count, JsonValueKind.Number)
                || (ReadFeatures(entry) is { } features && HoldsOther(features, names.InFeatures, JsonValueKind.Array)));

    private static bool HoldsOther(JsonElement holder, string name, JsonValueKind kind)
        => holder.TryGetProperty(name, out var member) && member.ValueKind != JsonValueKind.Null && member.ValueKind != kind;

    private static JsonElement? ReadFeatures(JsonElement entry)
        => entry.TryGetProperty("features", out var features) && features.ValueKind == JsonValueKind.Object ? features : null;

    private static JsonElement[]? ReadList(JsonElement? holder, string name)
        => holder is { } element && element.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? [.. list.EnumerateArray()]
            : null;

    private static bool HasCount(JsonElement entry, string name)
        => entry.TryGetProperty(name, out var count) && count.ValueKind == JsonValueKind.Number && count.GetInt64() > 0;

    private readonly record struct ChangeNames(string InEntry, string InFeatures, string Count);

    private readonly record struct LayerEntry(int LayerId, int Position, JsonElement Element);
}
