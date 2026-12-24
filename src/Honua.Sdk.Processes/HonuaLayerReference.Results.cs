// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Processes;

public sealed partial record HonuaLayerReference
{
    private const string GeoJsonMediaType = "application/geo+json";

    private static string FindLayerUri(Dictionary<string, JsonElement> outputs, string? outputId)
    {
        if (!string.IsNullOrWhiteSpace(outputId))
        {
            if (!outputs.TryGetValue(outputId, out var selected))
            {
                throw new InvalidOperationException($"Process results do not contain output '{outputId}'.");
            }

            return LayerUriOf(selected)
                ?? throw new InvalidOperationException($"Output '{outputId}' does not contain a layer: a GeoJSON FeatureCollection or a reference to one.");
        }

        if (WholeDocumentLayer(outputs) is { } whole)
        {
            return whole;
        }

        return outputs.Values.Select(LayerUriOf).FirstOrDefault(uri => uri is not null)
            ?? throw new InvalidOperationException("Process results do not contain a layer: a GeoJSON FeatureCollection or a reference to one.");
    }

    private static string? WholeDocumentLayer(Dictionary<string, JsonElement> outputs)
    {
        var isLayer = outputs.TryGetValue("type", out var type) && type.ValueKind == JsonValueKind.String &&
            type.GetString() == "FeatureCollection" &&
            outputs.TryGetValue("features", out var features) && features.ValueKind == JsonValueKind.Array;
        return isLayer
            ? EncodeGeoJsonDataUri(JsonSerializer.Serialize(outputs, ProcessesJsonContext.Default.DictionaryStringJsonElement))
            : null;
    }

    private static string? LayerUriOf(JsonElement member)
    {
        if (member.ValueKind == JsonValueKind.String)
        {
            return LayerUriOrNull(member.GetString());
        }

        if (member.ValueKind != JsonValueKind.Object || !MayHoldLayer(member))
        {
            return null;
        }

        if (member.TryGetProperty("href", out var href) && href.ValueKind == JsonValueKind.String)
        {
            return IsWebAddress(href.GetString()!) ? href.GetString() : LayerUriOrNull(href.GetString());
        }

        if (IsFeatureCollection(member))
        {
            return EncodeGeoJsonDataUri(member.GetRawText());
        }

        return member.TryGetProperty("value", out var value) ? LayerUriOf(value) : null;
    }

    private static bool MayHoldLayer(JsonElement member)
    {
        if (IsFeatureCollection(member))
        {
            return true;
        }

        var property = member.TryGetProperty("href", out _) ? "type" : "mediaType";
        return !member.TryGetProperty(property, out var mediaType) ||
            mediaType.ValueKind != JsonValueKind.String ||
            mediaType.GetString()!.Contains("json", StringComparison.OrdinalIgnoreCase);
    }

    private static string? LayerUriOrNull(string? text)
    {
        var uri = text?.Trim() ?? string.Empty;
        var namesLayer = uri.StartsWith("data:" + GeoJsonMediaType, StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("honua-feature-stream:", StringComparison.Ordinal);
        return namesLayer ? uri : null;
    }

    private static bool IsWebAddress(string text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static bool IsFeatureCollection(JsonElement element)
        => element.TryGetProperty("type", out var type) &&
           type.ValueKind == JsonValueKind.String &&
           type.GetString() == "FeatureCollection" &&
           element.TryGetProperty("features", out var features) &&
           features.ValueKind == JsonValueKind.Array;
}
