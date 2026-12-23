// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline;

internal static class FeatureComparison
{
    private const string Geometry = "geometry";

    // The server value of a field is no conflict when a known version has it or when it is already the edited one.
    public static IReadOnlyList<string> FindConflicts(FeatureRecord[] knownVersions, FeatureRecord current, FeatureEditFeature edited)
    {
        var fields = edited.Attributes
            .Where(field => knownVersions.Any(version => version.Attributes.ContainsKey(field.Key))
                && !knownVersions.Any(version => AreEqual(Find(version, field.Key), Find(current, field.Key)))
                && !Includes(Find(current, field.Key), field.Value))
            .Select(field => field.Key);
        return edited.Geometry is { } geometry
            && !knownVersions.Any(version => AreEqual(version.Geometry, current.Geometry))
            && !Includes(current.Geometry, geometry)
                ? [.. fields, Geometry]
                : [.. fields];
    }

    private static JsonElement? Find(FeatureRecord feature, string field)
        => feature.Attributes.TryGetValue(field, out var value) ? value : null;

    private static bool AreEqual(JsonElement? first, JsonElement? second)
        => IsNull(first) || IsNull(second)
            ? IsNull(first) == IsNull(second)
            : JsonElement.DeepEquals(first!.Value, second!.Value);

    // The server adds properties to a stored geometry, such as its spatial reference.
    private static bool Includes(JsonElement? current, JsonElement edited)
        => current is { ValueKind: JsonValueKind.Object } stored && edited.ValueKind == JsonValueKind.Object
            ? edited.EnumerateObject().All(property =>
                stored.TryGetProperty(property.Name, out var value) && JsonElement.DeepEquals(value, property.Value))
            : AreEqual(current, edited);

    private static bool IsNull(JsonElement? value)
        => value is null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined };
}
