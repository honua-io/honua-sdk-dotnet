// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Offline;

internal static class FeatureComparison
{
    private const string Geometry = "geometry";
    private static readonly HashSet<string> DescriptiveGeometryProperties =
        new(StringComparer.Ordinal) { "spatialReference", "crs", "bbox", "hasZ", "hasM" };

    // The server value of a field is no conflict when a known version has it or when it is already the edited one.
    public static IReadOnlyList<string> FindConflicts(FeatureRecord[] knownVersions, FeatureRecord current, FeatureEditFeature edited)
    {
        var fields = edited.Attributes
            .Where(field => knownVersions.Any(version => version.Attributes.ContainsKey(field.Key))
                && !knownVersions.Any(version => AreEqual(Find(version, field.Key), Find(current, field.Key)))
                && !AreEqual(Find(current, field.Key), field.Value))
            .Select(field => field.Key);
        return edited.Geometry is { } geometry
            && !knownVersions.Any(version => AreEqual(version.Geometry, current.Geometry))
            && !IsStoredFormOf(current.Geometry, geometry)
                ? [.. fields, Geometry]
                : [.. fields];
    }

    private static JsonElement? Find(FeatureRecord feature, string field)
        => feature.Attributes.TryGetValue(field, out var value) ? value : null;

    private static bool AreEqual(JsonElement? first, JsonElement? second)
        => IsNull(first) || IsNull(second)
            ? IsNull(first) == IsNull(second)
            : JsonElement.DeepEquals(first!.Value, second!.Value);

    // The server can describe a stored geometry with more properties than it was sent with. More coordinates are a change.
    private static bool IsStoredFormOf(JsonElement? current, JsonElement edited)
        => current is { ValueKind: JsonValueKind.Object } stored && edited.ValueKind == JsonValueKind.Object
            ? edited.EnumerateObject().All(property => AreEqual(FindProperty(stored, property.Name), property.Value))
                && stored.EnumerateObject().All(property =>
                    DescriptiveGeometryProperties.Contains(property.Name) || edited.TryGetProperty(property.Name, out _) || IsNull(property.Value))
            : AreEqual(current, edited);

    private static JsonElement? FindProperty(JsonElement container, string name)
        => container.TryGetProperty(name, out var value) ? value : null;

    private static bool IsNull(JsonElement? value)
        => value is null or { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined };
}
