// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaToolArgParser
{
    internal static string RequireString(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(elem.GetString()))
        {
            throw new ArgumentException($"Argument '{key}' must be a non-empty string.");
        }

        return elem.GetString()!.Trim();
    }

    internal static string? OptionalString(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return elem.ValueKind == JsonValueKind.String
            ? elem.GetString()
            : throw new ArgumentException($"Argument '{key}' must be a string.");
    }

    internal static int RequireNonNegativeInt(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind != JsonValueKind.Number || !elem.TryGetInt32(out var value) || value < 0)
        {
            throw new ArgumentException($"Argument '{key}' must be a non-negative integer.");
        }

        return value;
    }

    internal static int? OptionalNonNegativeInt(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return elem.ValueKind == JsonValueKind.Number && elem.TryGetInt32(out var value) && value >= 0
            ? value
            : throw new ArgumentException($"Argument '{key}' must be a non-negative integer.");
    }

    internal static int OptionalPositiveInt(IReadOnlyDictionary<string, JsonElement> args, string key, int fallback)
        => OptionalPositiveIntNullable(args, key) ?? fallback;

    internal static int? OptionalPositiveIntNullable(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return elem.ValueKind == JsonValueKind.Number && elem.TryGetInt32(out var value) && value >= 1
            ? value
            : throw new ArgumentException($"Argument '{key}' must be an integer >= 1.");
    }

    internal static double OptionalPositiveDouble(IReadOnlyDictionary<string, JsonElement> args, string key, double fallback)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return fallback;
        }

        return elem.ValueKind == JsonValueKind.Number && elem.TryGetDouble(out var value) && double.IsFinite(value) && value > 0
            ? value
            : throw new ArgumentException($"Argument '{key}' must be a positive finite number.");
    }

    internal static bool? OptionalBool(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return elem.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? elem.GetBoolean()
            : throw new ArgumentException($"Argument '{key}' must be a boolean.");
    }

    internal static IReadOnlyList<string>? OptionalStringList(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (elem.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException($"Argument '{key}' must be an array of strings.");
        }

        var list = new List<string>();
        foreach (var item in elem.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new ArgumentException($"Argument '{key}' must contain only strings.");
            }

            list.Add(item.GetString()!);
        }

        return list;
    }

    internal static bool? OptionalBool(
        IReadOnlyDictionary<string, JsonElement> args,
        string primaryKey,
        string aliasKey)
        => args.ContainsKey(primaryKey)
            ? OptionalBool(args, primaryKey)
            : OptionalBool(args, aliasKey);

    internal static IReadOnlyList<string>? OptionalStringList(
        IReadOnlyDictionary<string, JsonElement> args,
        string primaryKey,
        string aliasKey)
        => args.ContainsKey(primaryKey)
            ? OptionalStringList(args, primaryKey)
            : OptionalStringList(args, aliasKey);

    internal static (string? Crs, int? Wkid) OptionalOutputCrs(IReadOnlyDictionary<string, JsonElement> args)
    {
        if (args.TryGetValue("output_crs", out var crsElem) && crsElem.ValueKind != JsonValueKind.Null)
        {
            return ParseOutputCrsValue(crsElem, "output_crs");
        }

        if (args.TryGetValue("out_sr", out var srElem) && srElem.ValueKind != JsonValueKind.Null)
        {
            return ParseOutputCrsValue(srElem, "out_sr");
        }

        return (null, null);
    }

    private static (string? Crs, int? Wkid) ParseOutputCrsValue(JsonElement elem, string key)
    {
        if (elem.ValueKind == JsonValueKind.Number && elem.TryGetInt32(out var wkid) && wkid >= 1)
        {
            return ($"EPSG:{wkid.ToString(CultureInfo.InvariantCulture)}", wkid);
        }

        if (elem.ValueKind == JsonValueKind.String)
        {
            var raw = elem.GetString()?.Trim();
            if (string.IsNullOrEmpty(raw))
            {
                throw new ArgumentException($"Argument '{key}' must be a non-empty CRS string or positive WKID integer.");
            }

            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedWkid) && parsedWkid >= 1)
            {
                return ($"EPSG:{parsedWkid.ToString(CultureInfo.InvariantCulture)}", parsedWkid);
            }

            return (raw, TryExtractEpsgWkid(raw));
        }

        throw new ArgumentException($"Argument '{key}' must be a CRS string (for example 'EPSG:4326') or positive WKID integer.");
    }

    private static int? TryExtractEpsgWkid(string crs)
    {
        if (IsCrs84(crs))
        {
            return 4326;
        }

        if (crs.StartsWith("EPSG:", StringComparison.OrdinalIgnoreCase))
        {
            return TryParsePositiveWkid(crs.AsSpan(5));
        }

        if (crs.StartsWith("urn:ogc:def:crs:EPSG:", StringComparison.OrdinalIgnoreCase))
        {
            var lastColon = crs.AsSpan().LastIndexOf(':');
            return lastColon >= 0 ? TryParsePositiveWkid(crs.AsSpan(lastColon + 1)) : null;
        }

        if (crs.Contains("/def/crs/EPSG/", StringComparison.OrdinalIgnoreCase))
        {
            var lastSlash = crs.AsSpan().LastIndexOf('/');
            return lastSlash >= 0 ? TryParsePositiveWkid(crs.AsSpan(lastSlash + 1)) : null;
        }

        return null;
    }

    private static bool IsCrs84(string crs)
        => crs.Equals("CRS84", StringComparison.OrdinalIgnoreCase)
            || crs.Equals("OGC:CRS84", StringComparison.OrdinalIgnoreCase)
            || crs.Equals("urn:ogc:def:crs:OGC:1.3:CRS84", StringComparison.OrdinalIgnoreCase)
            || crs.Equals("http://www.opengis.net/def/crs/OGC/1.3/CRS84", StringComparison.OrdinalIgnoreCase)
            || crs.Equals("https://www.opengis.net/def/crs/OGC/1.3/CRS84", StringComparison.OrdinalIgnoreCase);

    private static int? TryParsePositiveWkid(ReadOnlySpan<char> span)
        => int.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wkid) && wkid >= 1
            ? wkid
            : null;

    internal static Dictionary<string, JsonElement> RequireObjectMap(IReadOnlyDictionary<string, JsonElement> args, string key)
    {
        if (!args.TryGetValue(key, out var elem) || elem.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException($"Argument '{key}' must be a JSON object.");
        }

        var map = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var prop in elem.EnumerateObject())
        {
            map[prop.Name] = prop.Value.Clone();
        }

        return map;
    }
}
