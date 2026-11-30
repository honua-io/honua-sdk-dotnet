// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes.Exceptions;

namespace Honua.Sdk.Scenes;

internal static class HonuaSceneCatalogJsonParser
{
    public static IReadOnlyList<HonuaSceneCatalogSummary> ParseSceneCatalogList(JsonDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        try
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !TryGetProperty(root, "scenes", out var scenesElement) ||
                scenesElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("Scene catalog list response must contain a 'scenes' array.");
            }

            return scenesElement.EnumerateArray().Select(ParseCatalogSummary).ToArray();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw new HonuaSceneException("Honua scene catalog list response was malformed.", ex);
        }
    }

    public static HonuaSceneCatalogMetadata ParseSceneCatalogMetadata(JsonDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        try
        {
            var root = RequireObject(document.RootElement, "Scene catalog metadata response must be a JSON object.");
            return new HonuaSceneCatalogMetadata
            {
                Id = GetRequiredString(root, "id", "Scene metadata is missing an 'id'."),
                Name = GetRequiredString(root, "name", "Scene metadata is missing a 'name'."),
                Description = GetOptionalString(root, "description"),
                ServingFormat = GetOptionalString(root, "servingFormat"),
                ContentKind = GetOptionalString(root, "contentKind"),
                Center = ParseCoordinate(root),
                Bounds = ParseBounds(root),
                Capabilities = GetStringArray(root, "capabilities"),
                Attribution = GetStringArray(root, "attribution"),
                Auth = ParseAuth(root),
                Links = ParseLinks(root),
                UpdatedAt = GetDateTimeOffset(root, "updatedAt"),
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw new HonuaSceneException("Honua scene catalog metadata response was malformed.", ex);
        }
    }

    public static HonuaSceneCatalogResolution ParseSceneCatalogResolution(JsonDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        try
        {
            var root = RequireObject(document.RootElement, "Scene catalog resolution response must be a JSON object.");
            var sceneId = GetRequiredString(root, "sceneId", "Scene resolution is missing a 'sceneId'.");
            var auth = ParseAuth(root);

            if (!TryGetProperty(root, "endpoints", out var endpointsElement) ||
                endpointsElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("Scene resolution response must contain an 'endpoints' array.");
            }

            var endpoints = endpointsElement.EnumerateArray()
                .Select(item => ParseResolvedEndpoint(item, auth))
                .ToArray();

            return new HonuaSceneCatalogResolution
            {
                SceneId = sceneId,
                ServingFormat = GetOptionalString(root, "servingFormat"),
                ContentKind = GetOptionalString(root, "contentKind"),
                Endpoints = endpoints,
                Capabilities = GetStringArray(root, "capabilities"),
                Auth = auth,
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw new HonuaSceneException("Honua scene catalog resolution response was malformed.", ex);
        }
    }

    private static HonuaSceneCatalogSummary ParseCatalogSummary(JsonElement element)
    {
        var obj = RequireObject(element, "Scene catalog list entries must be JSON objects.");
        return new HonuaSceneCatalogSummary
        {
            Id = GetRequiredString(obj, "id", "Scene summary is missing an 'id'."),
            Name = GetRequiredString(obj, "name", "Scene summary is missing a 'name'."),
            Description = GetOptionalString(obj, "description"),
            ServingFormat = GetOptionalString(obj, "servingFormat"),
            ContentKind = GetOptionalString(obj, "contentKind"),
            Bounds = ParseBounds(obj),
            Capabilities = GetStringArray(obj, "capabilities"),
            Attribution = GetStringArray(obj, "attribution"),
            Auth = ParseAuth(obj),
            UpdatedAt = GetDateTimeOffset(obj, "updatedAt"),
        };
    }

    private static HonuaSceneResolvedEndpoint ParseResolvedEndpoint(JsonElement element, HonuaSceneAuthRequirements inheritedAuth)
    {
        var obj = RequireObject(element, "Resolved scene endpoint entries must be JSON objects.");
        var kind = GetRequiredString(obj, "kind", "Resolved scene endpoint is missing 'kind'.");
        var endpointFormat = GetRequiredString(obj, "endpointFormat", $"Resolved scene endpoint '{kind}' is missing 'endpointFormat'.");
        var url = GetRequiredSafeUri(obj, "url", $"Resolved scene endpoint '{kind}' is missing a valid credential-free 'url'.");

        return new HonuaSceneResolvedEndpoint
        {
            Kind = kind,
            EndpointFormat = endpointFormat,
            Url = url,
            MediaType = GetOptionalString(obj, "mediaType"),
            Format = GetOptionalString(obj, "format"),
            RequiresAuthentication = GetBool(obj, "requiresAuthentication") ?? inheritedAuth.RequiresAuthentication,
            AccessSession = ParseAccessSessionAffordance(obj),
        };
    }

    private static HonuaSceneAccessSessionAffordance? ParseAccessSessionAffordance(JsonElement element)
    {
        if (!TryGetProperty(element, "accessSession", out var sessionElement) ||
            sessionElement.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var obj = RequireObject(sessionElement, "Resolved scene endpoint 'accessSession' must be a JSON object.");
        return new HonuaSceneAccessSessionAffordance
        {
            Href = GetRequiredSafeUri(obj, "href", "Access-session affordance is missing a valid credential-free 'href'."),
            Method = GetRequiredString(obj, "method", "Access-session affordance is missing 'method'.").Trim(),
        };
    }

    private static HonuaSceneAuthRequirements ParseAuth(JsonElement root)
    {
        if (!TryGetProperty(root, "auth", out var authElement) || authElement.ValueKind != JsonValueKind.Object)
        {
            return HonuaSceneAuthRequirements.None;
        }

        return new HonuaSceneAuthRequirements
        {
            RequiresAuthentication = GetBool(authElement, "requiresAuthentication") ?? false,
            Schemes = GetStringArray(authElement, "schemes"),
            Policy = GetOptionalString(authElement, "policy"),
        };
    }

    private static HonuaSceneBounds? ParseBounds(JsonElement root)
    {
        if (!TryGetProperty(root, "bounds", out var bounds) || bounds.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var west = GetDouble(bounds, "west", "minLongitude");
        var south = GetDouble(bounds, "south", "minLatitude");
        var east = GetDouble(bounds, "east", "maxLongitude");
        var north = GetDouble(bounds, "north", "maxLatitude");

        if (!west.HasValue || !south.HasValue || !east.HasValue || !north.HasValue)
        {
            return null;
        }

        return new HonuaSceneBounds
        {
            MinLongitude = west.Value,
            MinLatitude = south.Value,
            MaxLongitude = east.Value,
            MaxLatitude = north.Value,
            MinHeight = GetDouble(bounds, "minHeight"),
            MaxHeight = GetDouble(bounds, "maxHeight"),
        };
    }

    private static HonuaSceneCoordinate? ParseCoordinate(JsonElement root)
    {
        if (!TryGetProperty(root, "center", out var coordinate) || coordinate.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var latitude = GetDouble(coordinate, "latitude");
        var longitude = GetDouble(coordinate, "longitude");
        return latitude.HasValue && longitude.HasValue
            ? new HonuaSceneCoordinate
            {
                Latitude = latitude.Value,
                Longitude = longitude.Value,
                Height = GetDouble(coordinate, "height"),
            }
            : null;
    }

    private static HonuaSceneLink[] ParseLinks(JsonElement root)
    {
        if (!TryGetProperty(root, "links", out var links) || links.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<HonuaSceneLink>();
        }

        return links.EnumerateArray().Select(ParseLink).ToArray();
    }

    private static HonuaSceneLink ParseLink(JsonElement link)
    {
        var obj = RequireObject(link, "Scene link entries must be JSON objects.");
        return new HonuaSceneLink
        {
            Rel = GetRequiredString(obj, "rel", "Scene link is missing 'rel'."),
            Href = GetRequiredSafeUri(obj, "href", "Scene link is missing a valid 'href'."),
            Type = GetOptionalString(obj, "type"),
            Title = GetOptionalString(obj, "title"),
        };
    }

    internal static JsonElement RequireObject(JsonElement element, string errorMessage)
        => element.ValueKind == JsonValueKind.Object
            ? element
            : throw new InvalidOperationException(errorMessage);

    internal static Uri GetRequiredSafeUri(JsonElement element, string propertyName, string errorMessage)
    {
        var raw = GetRequiredString(element, propertyName, errorMessage);
        if (!Uri.TryCreate(raw, UriKind.RelativeOrAbsolute, out var uri))
        {
            throw new FormatException($"Invalid scene URI '{raw}'.");
        }

        if (uri.IsAbsoluteUri && (!HonuaSceneUriSecurity.IsHttpScheme(uri.Scheme) || HonuaSceneUriSecurity.HasUserInfo(uri)))
        {
            throw new InvalidOperationException($"Scene URI '{propertyName}' must be an HTTP(S) URI without user-info.");
        }

        if (!uri.IsAbsoluteUri && raw.StartsWith("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Scene URI '{propertyName}' cannot be a protocol-relative URI.");
        }

        return uri;
    }

    internal static string GetRequiredString(JsonElement element, string propertyName, string errorMessage)
        => GetOptionalString(element, propertyName) ?? throw new InvalidOperationException(errorMessage);

    internal static string? GetOptionalString(JsonElement element, string propertyName)
    {
        if (TryGetProperty(element, propertyName, out var value) && value.ValueKind == JsonValueKind.String)
        {
            var text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }

        return null;
    }

    internal static string[] GetStringArray(JsonElement element, string propertyName)
    {
        if (!TryGetProperty(element, propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToArray();
    }

    internal static bool? GetBool(JsonElement element, string propertyName)
        => TryGetProperty(element, propertyName, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    internal static double? GetDouble(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (TryGetProperty(element, propertyName, out var value) && value.ValueKind == JsonValueKind.Number)
            {
                return value.GetDouble();
            }
        }

        return null;
    }

    internal static DateTimeOffset? GetDateTimeOffset(JsonElement element, string propertyName)
    {
        if (TryGetProperty(element, propertyName, out var value) &&
            value.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    internal static bool TryGetProperty(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out value))
        {
            return true;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }
}
