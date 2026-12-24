// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Abstractions.Features;

internal readonly record struct FeatureContent(IReadOnlyDictionary<string, JsonElement>? Attributes, JsonElement? Geometry)
{
    public bool IsSameAs(FeatureContent other)
        => HasSameAttributes(Attributes, other.Attributes) &&
            (Geometry is { } geometry
                ? other.Geometry is { } otherGeometry && JsonElement.DeepEquals(geometry, otherGeometry)
                : other.Geometry is null);

    private static bool HasSameAttributes(
        IReadOnlyDictionary<string, JsonElement>? attributes, IReadOnlyDictionary<string, JsonElement>? others)
        => attributes is null || others is null
            ? attributes is null && others is null
            : attributes.Count == others.Count && attributes.All(attribute =>
                others.TryGetValue(attribute.Key, out var value) && JsonElement.DeepEquals(attribute.Value, value));
}
