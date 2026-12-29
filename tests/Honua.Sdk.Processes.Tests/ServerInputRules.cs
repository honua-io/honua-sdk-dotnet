// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Processes.Tests;

// Reads process inputs the way the pinned server does, and says what the server would refuse.
internal static partial class ServerInputRules
{
    private const string GeoJsonDataUri = "data:application/geo+json;base64,";
    private const string DurableStream = "honua-feature-stream:v2;";
    private const int DefaultSrid = 4326;

    public static string? Refuse(JsonElement process, JsonElement inputs)
    {
        var declared = process.GetProperty("inputs");
        foreach (var input in inputs.EnumerateObject())
        {
            if (!declared.TryGetProperty(input.Name, out var description))
            {
                return $"Unknown input '{input.Name}' for process '{process.GetProperty("id").GetString()}'.";
            }

            if (!Fits(input.Value, description.GetProperty("schema")))
            {
                return $"Input '{input.Name}' is not a valid {description.GetProperty("schema").GetRawText()}: {input.Value.GetRawText()}";
            }
        }

        if (inputs.TryGetProperty("sourceCrs", out var source) && !RecognizedCrs().IsMatch(source.GetString()!))
        {
            return $"'sourceCrs' value '{source.GetString()}' is not a recognized SRID.";
        }

        var missing = declared.EnumerateObject()
            .Where(input => input.Value.TryGetProperty("minOccurs", out var least) && least.GetInt32() > 0)
            .Select(input => input.Name)
            .FirstOrDefault(name => !inputs.TryGetProperty(name, out _));
        return missing is null ? null : $"Missing required input '{missing}'.";
    }

    public static IEnumerable<int> LayerSrids(JsonElement process, JsonElement inputs) =>
        inputs.EnumerateObject()
            .Where(input => TakesGeoJson(process.GetProperty("inputs").GetProperty(input.Name).GetProperty("schema")))
            .Select(input => (input.Name, Layer: ReadLayer(input.Value)))
            .Where(input => input.Layer is not null)
            .Select(input => input.Name == "input" && inputs.TryGetProperty("sourceCrs", out var source)
                ? int.Parse(RecognizedCrs().Match(source.GetString()!).Groups[1].ValueSpan, CultureInfo.InvariantCulture)
                : SridOf(input.Layer!.Value));

    public static bool CanAlign(IReadOnlyCollection<int> srids) =>
        srids.Distinct().Count() < 2 || srids.All(srid => srid is 4326 or 3857);

    public static int SridOf(JsonElement layer) =>
        layer.TryGetProperty("honua:spatialReference", out var label) &&
        label.GetProperty("state").GetString() == "known"
            ? label.GetProperty("srid").GetInt32()
            : DefaultSrid;

    public static JsonElement? ReadLayer(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            return value.TryGetProperty("features", out _) ? value : null;
        }

        var text = value.GetString()!;
        return text.StartsWith(GeoJsonDataUri, StringComparison.Ordinal)
            ? JsonElement.Parse(Convert.FromBase64String(text[GeoJsonDataUri.Length..]))
            : null;
    }

    [GeneratedRegex(@"^(?:EPSG:|urn:ogc:def:crs:EPSG:[^:]*:)?([1-9]\d*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RecognizedCrs();

    private static bool TakesGeoJson(JsonElement schema) =>
        schema.TryGetProperty("oneOf", out _) && schema.GetRawText().Contains("geo+json", StringComparison.Ordinal);

    private static bool Fits(JsonElement value, JsonElement schema)
    {
        if (TakesGeoJson(schema))
        {
            return schema.GetRawText().Contains("wkb", StringComparison.Ordinal) || IsLayer(value);
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        return schema.GetProperty("type").GetString() switch
        {
            "string" => value.ValueKind == JsonValueKind.String,
            "integer" => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
            "number" => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number),
            "boolean" => bool.TryParse(text, out _),
            "array" => value.ValueKind == JsonValueKind.Array || text.TrimStart().StartsWith('['),
            _ => value.ValueKind == JsonValueKind.Object
        };
    }

    private static bool IsLayer(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            return value.TryGetProperty("href", out _) || IsCollection(value);
        }

        return value.ValueKind == JsonValueKind.String &&
            (value.GetString()!.StartsWith(DurableStream, StringComparison.Ordinal) || (ReadLayer(value) is { } layer && IsCollection(layer)));
    }

    private static bool IsCollection(JsonElement layer) =>
        layer.TryGetProperty("type", out var type) && type.GetString() == "FeatureCollection";
}
