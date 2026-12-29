// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Scenes;

namespace Honua.Sdk.Scenes;

internal static partial class HonuaSceneJsonParser
{
    private static HonuaSceneBounds? ParseBounds(JsonElement root)
    {
        if (TryGetProperty(root, "bounds", out var bounds) && bounds.ValueKind == JsonValueKind.Object)
        {
            var minLongitude = GetDouble(bounds, "minLongitude", "west", "xmin");
            var minLatitude = GetDouble(bounds, "minLatitude", "south", "ymin");
            var maxLongitude = GetDouble(bounds, "maxLongitude", "east", "xmax");
            var maxLatitude = GetDouble(bounds, "maxLatitude", "north", "ymax");

            if (minLongitude.HasValue && minLatitude.HasValue && maxLongitude.HasValue && maxLatitude.HasValue)
            {
                return new HonuaSceneBounds
                {
                    MinLongitude = minLongitude.Value,
                    MinLatitude = minLatitude.Value,
                    MaxLongitude = maxLongitude.Value,
                    MaxLatitude = maxLatitude.Value,
                    MinHeight = GetDouble(bounds, "minHeight", "zmin"),
                    MaxHeight = GetDouble(bounds, "maxHeight", "zmax"),
                };
            }
        }

        if (!TryGetProperty(root, "bbox", out var bbox) || bbox.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var values = bbox.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Number)
            .Select(item => item.GetDouble())
            .ToArray();

        return values.Length switch
        {
            >= 6 => new HonuaSceneBounds
            {
                MinLongitude = values[0],
                MinLatitude = values[1],
                MinHeight = values[2],
                MaxLongitude = values[3],
                MaxLatitude = values[4],
                MaxHeight = values[5],
            },
            >= 4 => new HonuaSceneBounds
            {
                MinLongitude = values[0],
                MinLatitude = values[1],
                MaxLongitude = values[2],
                MaxLatitude = values[3],
            },
            _ => null,
        };
    }

    private static HonuaSceneCoordinate? ParseCoordinate(JsonElement root, string propertyName)
    {
        if (!TryGetProperty(root, propertyName, out var coordinate))
        {
            return null;
        }

        if (coordinate.ValueKind == JsonValueKind.Object)
        {
            var latitude = GetDouble(coordinate, "latitude", "lat", "y");
            var longitude = GetDouble(coordinate, "longitude", "lon", "lng", "x");
            if (latitude.HasValue && longitude.HasValue)
            {
                return new HonuaSceneCoordinate
                {
                    Latitude = latitude.Value,
                    Longitude = longitude.Value,
                    Height = GetDouble(coordinate, "height", "z"),
                };
            }
        }

        if (coordinate.ValueKind == JsonValueKind.Array)
        {
            var values = coordinate.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Number)
                .Select(item => item.GetDouble())
                .ToArray();

            if (values.Length >= 2)
            {
                return new HonuaSceneCoordinate
                {
                    Longitude = values[0],
                    Latitude = values[1],
                    Height = values.Length >= 3 ? values[2] : null,
                };
            }
        }

        return null;
    }

    private static HonuaSceneLink[] ParseLinks(JsonElement root)
    {
        if (!TryGetProperty(root, "links", out var links) || links.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<HonuaSceneLink>();
        }

        return links.EnumerateArray()
            .Where(link => link.ValueKind == JsonValueKind.Object)
            .Select(link =>
            {
                var rel = GetString(link, "rel") ?? "related";
                var href = GetUri(link, "href", "url")
                    ?? throw new InvalidOperationException("Scene link is missing an href.");

                return new HonuaSceneLink
                {
                    Rel = rel,
                    Href = href,
                    Type = GetString(link, "type", "mediaType"),
                    Title = GetString(link, "title"),
                };
            })
            .ToArray();
    }

    private static string? GetString(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (TryGetProperty(element, propertyName, out var value) && value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
        }

        return null;
    }

    private static string[] GetStringArray(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (!TryGetProperty(element, propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString() ?? string.Empty)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToArray();
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return SplitCsv(value.GetString()).ToArray();
            }
        }

        return Array.Empty<string>();
    }

    private static Uri? GetUri(JsonElement element, params string[] propertyNames)
    {
        var value = GetString(element, propertyNames);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.StartsWith("//", StringComparison.Ordinal) ||
            trimmed[0] == '\\' ||
            !Uri.TryCreate(trimmed, UriKind.RelativeOrAbsolute, out var uri))
        {
            throw new FormatException($"Invalid scene URL: {value}");
        }

        if (uri.IsAbsoluteUri)
        {
            var isHttp = string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
            if (!isHttp || !string.IsNullOrEmpty(uri.UserInfo) || HasAuthorityUserInfo(trimmed))
            {
                throw new FormatException("Unsafe scene URL scheme or credentials.");
            }
        }

        return uri;
    }

    private static bool HasAuthorityUserInfo(string raw)
    {
        var schemeSep = raw.IndexOf("://", StringComparison.Ordinal);
        if (schemeSep < 0)
        {
            return false;
        }

        var start = schemeSep + 3;
        var end = raw.AsSpan(start).IndexOfAny(['/', '?', '#']);
        var authority = end < 0 ? raw.AsSpan(start) : raw.AsSpan(start, end);
        return authority.Contains('@');
    }

    private static bool? GetBool(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (!TryGetProperty(element, propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                return value.GetBoolean();
            }

            if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static double? GetDouble(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (!TryGetProperty(element, propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number)
            {
                return value.GetDouble();
            }

            if (value.ValueKind == JsonValueKind.String &&
                double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static int? GetInt(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (!TryGetProperty(element, propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String &&
                int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static DateTimeOffset? GetDateTimeOffset(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (TryGetProperty(element, propertyName, out var value) &&
                value.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
        => HonuaSceneCatalogJsonParser.TryGetProperty(element, propertyName, out value);

    private static string[] SplitCsv(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? Array.Empty<string>()
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static void AddCapability(HashSet<string> capabilities, string? capability)
    {
        if (!string.IsNullOrWhiteSpace(capability))
        {
            capabilities.Add(capability);
        }
    }

    private static string NormalizeAccessMode(string value)
    {
        var mode = value.Trim().Replace('_', '-').ToUpperInvariant();
        return mode switch
        {
            "SIGNEDURL" or "SIGNED-URL" => HonuaSceneAccessModes.SignedUrl,
            "HEADER" or "HEADERS" => HonuaSceneAccessModes.Headers,
            "PROXY" => HonuaSceneAccessModes.Proxy,
            "PUBLIC" => HonuaSceneAccessModes.Public,
            _ => value.Trim().Replace('_', '-'),
        };
    }

    private static HonuaHttpException Malformed(Exception ex)
        => SceneFailures.Invalid("Honua scene response was malformed.", ex);
}
