// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.OgcFeatures.Internal;

// A JSON merge patch merges an object into the stored one. These patches leave exactly the new object instead.
internal static class MergePatchReplacement
{
    public static bool NeedsStoredValue(JsonElement value) => value.ValueKind == JsonValueKind.Object;

    public static bool CanExpress(JsonElement value)
        => value.ValueKind != JsonValueKind.Object ||
            value.EnumerateObject().All(member => member.Value.ValueKind != JsonValueKind.Null && CanExpress(member.Value));

    public static JsonElement Create(JsonElement value, JsonElement? stored)
    {
        if (value.ValueKind != JsonValueKind.Object || stored is not { ValueKind: JsonValueKind.Object } storedObject)
        {
            return value;
        }

        var patch = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var member in storedObject.EnumerateObject())
        {
            patch[member.Name] = JsonElement.Parse("null");
        }

        foreach (var member in value.EnumerateObject())
        {
            patch[member.Name] = Create(
                member.Value, storedObject.TryGetProperty(member.Name, out var storedMember) ? storedMember : null);
        }

        return JsonSerializer.SerializeToElement(patch, OgcFeaturesJsonContext.Default.DictionaryStringJsonElement);
    }
}
