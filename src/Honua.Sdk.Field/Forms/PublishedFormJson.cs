// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Field.Forms;

internal static class PublishedFormJson
{
    internal static JsonElement Property(this JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out var value) ? value : default;

    internal static IEnumerable<JsonElement> Items(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Array ? node.EnumerateArray() : [];

    internal static string? Text(this JsonElement node, string name) =>
        node.Property(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    internal static string RequiredText(this JsonElement node, string name) =>
        node.Text(name) is { Length: > 0 } value
            ? value
            : throw new FormPackageException($"The published form package is missing {name}.");

    internal static int? Integer(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Number && node.TryGetInt32(out var value) ? value : null;

    internal static double? Number(this JsonElement node) =>
        node.ValueKind == JsonValueKind.Number && node.TryGetDouble(out var value) ? value : null;
}
