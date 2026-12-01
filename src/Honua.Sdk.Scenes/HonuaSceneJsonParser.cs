// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Scenes;

namespace Honua.Sdk.Scenes;

internal static partial class HonuaSceneJsonParser
{
    public static IReadOnlyList<HonuaSceneSummary> ParseSceneList(JsonDocument document)
    {
        try
        {
            var items = EnumerateSceneItems(document.RootElement).ToArray();
            return items.Select(ParseSceneSummary).ToArray();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw Malformed(ex);
        }
    }

    public static HonuaSceneMetadata ParseSceneMetadata(JsonDocument document)
    {
        try
        {
            return ParseSceneMetadata(document.RootElement);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw Malformed(ex);
        }
    }

    public static HonuaSceneResolution ParseSceneResolution(JsonDocument document, string fallbackSceneId)
    {
        try
        {
            var root = document.RootElement;
            var sceneId = GetString(root, "sceneId", "id") ?? fallbackSceneId;
            var access = ParseAccessEnvelope(root);
            var tileset = ParseEndpoint(root, HonuaSceneCapabilities.ThreeDimensionalTiles, "tileset", "tilesetUrl", access);
            var terrain = ParseEndpoint(root, HonuaSceneCapabilities.Terrain, "terrain", "terrainUrl", access);
            var endpoints = ParseEndpointArray(root, access)
                .Concat(
                    new[] { tileset, terrain }
                        .Where(endpoint => endpoint is not null)
                        .Cast<HonuaSceneEndpoint>())
                .DistinctBy(endpoint => $"{endpoint.Kind}\n{endpoint.Url}")
                .ToArray();
            var capabilities = ParseCapabilities(root, endpoints);

            return new HonuaSceneResolution
            {
                SceneId = sceneId,
                TilesetUrl = GetUri(root, "tilesetUrl") ?? tileset?.Url ?? FindEndpointUrl(endpoints, HonuaSceneCapabilities.ThreeDimensionalTiles),
                TerrainUrl = GetUri(root, "terrainUrl") ?? terrain?.Url ?? FindEndpointUrl(endpoints, HonuaSceneCapabilities.Terrain),
                Endpoints = endpoints,
                Capabilities = capabilities,
                Auth = ParseAuth(root),
                ExpiresAt = GetDateTimeOffset(root, "expiresAt", "expiration", "validUntil"),
                Access = access,
                RawResponse = root.Clone(),
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw Malformed(ex);
        }
    }

    private static HonuaSceneSummary ParseSceneSummary(JsonElement element)
    {
        var id = GetString(element, "id", "sceneId")
            ?? throw new InvalidOperationException("Scene item is missing an id.");
        var access = ParseAccessEnvelope(element);
        var tileset = ParseEndpoint(element, HonuaSceneCapabilities.ThreeDimensionalTiles, "tileset", "tilesetUrl", access);
        var terrain = ParseEndpoint(element, HonuaSceneCapabilities.Terrain, "terrain", "terrainUrl", access);
        var endpoints = new[] { tileset, terrain }.Where(endpoint => endpoint is not null).Cast<HonuaSceneEndpoint>().ToArray();

        return new HonuaSceneSummary
        {
            Id = id,
            Name = GetString(element, "name", "title") ?? id,
            Description = GetString(element, "description"),
            Bounds = ParseBounds(element),
            Capabilities = ParseCapabilities(element, endpoints),
            Attribution = ParseAttribution(element),
            Auth = ParseAuth(element),
            UpdatedAt = GetDateTimeOffset(element, "updatedAt", "modifiedAt", "lastModified"),
            RawResponse = element.Clone(),
        };
    }

    private static HonuaSceneMetadata ParseSceneMetadata(JsonElement element)
    {
        var id = GetString(element, "id", "sceneId")
            ?? throw new InvalidOperationException("Scene metadata is missing an id.");
        var access = ParseAccessEnvelope(element);
        var tileset = ParseEndpoint(element, HonuaSceneCapabilities.ThreeDimensionalTiles, "tileset", "tilesetUrl", access);
        var terrain = ParseEndpoint(element, HonuaSceneCapabilities.Terrain, "terrain", "terrainUrl", access);
        var endpoints = new[] { tileset, terrain }
            .Where(endpoint => endpoint is not null)
            .Cast<HonuaSceneEndpoint>()
            .ToArray();

        return new HonuaSceneMetadata
        {
            Id = id,
            Name = GetString(element, "name", "title") ?? id,
            Description = GetString(element, "description"),
            Tileset = tileset,
            Terrain = terrain,
            Center = ParseCoordinate(element, "center"),
            Bounds = ParseBounds(element),
            Capabilities = ParseCapabilities(element, endpoints),
            Attribution = ParseAttribution(element),
            Auth = ParseAuth(element),
            Links = ParseLinks(element),
            UpdatedAt = GetDateTimeOffset(element, "updatedAt", "modifiedAt", "lastModified"),
            RawResponse = element.Clone(),
        };
    }

    private static JsonElement[] EnumerateSceneItems(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray().ToArray();
        }

        foreach (var propertyName in new[] { "scenes", "items", "features" })
        {
            if (TryGetProperty(root, propertyName, out var items) && items.ValueKind == JsonValueKind.Array)
            {
                return items.EnumerateArray().ToArray();
            }
        }

        throw new InvalidOperationException("Scene list response must contain a scenes array.");
    }

    private static HonuaSceneEndpoint? ParseEndpoint(
        JsonElement root,
        string defaultKind,
        string objectPropertyName,
        string urlPropertyName,
        HonuaSceneAccessEnvelope? inheritedAccess)
    {
        var inheritedRequiresAuthentication = ParseAuth(root).RequiresAuthentication;

        if (TryGetProperty(root, objectPropertyName, out var endpoint) && endpoint.ValueKind == JsonValueKind.Object)
        {
            return ParseEndpointObject(endpoint, defaultKind, inheritedRequiresAuthentication, inheritedAccess);
        }

        if (TryGetProperty(root, "endpoints", out var endpoints) &&
            endpoints.ValueKind == JsonValueKind.Object &&
            TryGetProperty(endpoints, objectPropertyName, out endpoint) &&
            endpoint.ValueKind == JsonValueKind.Object)
        {
            return ParseEndpointObject(endpoint, defaultKind, inheritedRequiresAuthentication, inheritedAccess);
        }

        var url = GetUri(root, urlPropertyName);
        if (url is null)
        {
            return null;
        }

        return new HonuaSceneEndpoint
        {
            Kind = defaultKind,
            Url = url,
            MediaType = defaultKind == HonuaSceneCapabilities.ThreeDimensionalTiles
                ? "application/json"
                : null,
            Format = defaultKind,
            RequiresAuthentication = ParseAuth(root).RequiresAuthentication,
            Access = inheritedAccess,
        };
    }

    private static HonuaSceneEndpoint ParseEndpointObject(
        JsonElement endpoint,
        string defaultKind,
        bool inheritedRequiresAuthentication,
        HonuaSceneAccessEnvelope? inheritedAccess)
    {
        var url = GetUri(endpoint, "url", "href")
            ?? throw new InvalidOperationException($"Scene endpoint '{defaultKind}' is missing a url.");
        var access = ParseAccessEnvelope(endpoint) ?? inheritedAccess;

        return new HonuaSceneEndpoint
        {
            Kind = GetString(endpoint, "kind", "type") ?? defaultKind,
            Url = url,
            MediaType = GetString(endpoint, "mediaType", "contentType"),
            Format = GetString(endpoint, "format") ?? defaultKind,
            RequiresAuthentication = GetBool(endpoint, "requiresAuthentication", "requiresAuth") ?? inheritedRequiresAuthentication,
            Headers = ParseHeaders(endpoint),
            Access = access,
        };
    }

    private static HonuaSceneEndpoint[] ParseEndpointArray(
        JsonElement root,
        HonuaSceneAccessEnvelope? inheritedAccess)
    {
        if (!TryGetProperty(root, "endpoints", out var endpoints) || endpoints.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<HonuaSceneEndpoint>();
        }

        var inheritedRequiresAuthentication = ParseAuth(root).RequiresAuthentication;
        return endpoints.EnumerateArray()
            .Where(endpoint => endpoint.ValueKind == JsonValueKind.Object)
            .Select(endpoint => ParseEndpointObject(
                endpoint,
                GetString(endpoint, "kind", "type") ?? "resource",
                inheritedRequiresAuthentication,
                inheritedAccess))
            .ToArray();
    }

    private static Uri? FindEndpointUrl(IReadOnlyList<HonuaSceneEndpoint> endpoints, string kind)
        => endpoints.FirstOrDefault(endpoint =>
            string.Equals(endpoint.Kind, kind, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(endpoint.Format, kind, StringComparison.OrdinalIgnoreCase))?.Url;

    private static Dictionary<string, string> ParseHeaders(JsonElement endpoint)
    {
        if (!TryGetProperty(endpoint, "headers", out var headers) || headers.ValueKind != JsonValueKind.Object)
        {
            return new Dictionary<string, string>();
        }

        return headers.EnumerateObject()
            .Where(property => property.Value.ValueKind == JsonValueKind.String)
            .ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty, StringComparer.OrdinalIgnoreCase);
    }

    private static string[] ParseCapabilities(JsonElement root, IReadOnlyList<HonuaSceneEndpoint> endpoints)
    {
        var capabilities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (TryGetProperty(root, "capabilities", out var value))
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String))
                {
                    AddCapability(capabilities, item.GetString());
                }
            }
            else if (value.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in value.EnumerateObject())
                {
                    if (property.Value.ValueKind != JsonValueKind.False)
                    {
                        AddCapability(capabilities, property.Name);
                    }
                }
            }
            else if (value.ValueKind == JsonValueKind.String)
            {
                foreach (var capability in SplitCsv(value.GetString()))
                {
                    AddCapability(capabilities, capability);
                }
            }
        }

        foreach (var endpoint in endpoints)
        {
            AddCapability(capabilities, endpoint.Kind);
            AddCapability(capabilities, endpoint.Format);
        }

        return capabilities.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string[] ParseAttribution(JsonElement root)
    {
        foreach (var propertyName in new[] { "attribution", "attributions" })
        {
            if (!TryGetProperty(root, propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return new[] { value.GetString() ?? string.Empty };
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString() ?? string.Empty)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToArray();
            }
        }

        return Array.Empty<string>();
    }

    private static HonuaSceneAuthRequirements ParseAuth(JsonElement root)
    {
        var auth = TryGetProperty(root, "auth", out var authElement) && authElement.ValueKind == JsonValueKind.Object
            ? authElement
            : root;

        var isPublic = GetBool(auth, "public", "isPublic");
        var requiresAuthentication =
            GetBool(auth, "requiresAuthentication", "requiresAuth", "required") ??
            GetBool(root, "requiresAuthentication", "requiresAuth") ??
            (isPublic.HasValue ? !isPublic.Value : false);

        return new HonuaSceneAuthRequirements
        {
            RequiresAuthentication = requiresAuthentication,
            Schemes = GetStringArray(auth, "schemes", "methods"),
            Policy = GetString(auth, "policy", "policyId"),
        };
    }

    private static HonuaSceneAccessEnvelope? ParseAccessEnvelope(JsonElement root)
    {
        var hasAccessObject =
            TryGetProperty(root, "access", out var accessElement) &&
            accessElement.ValueKind == JsonValueKind.Object;
        var access = hasAccessObject ? accessElement : root;
        var rawMode = hasAccessObject
            ? GetString(access, "mode", "accessMode", "type")
            : GetString(access, "mode", "accessMode") ?? GetString(root, "accessMode");

        if (string.IsNullOrWhiteSpace(rawMode) && !hasAccessObject)
        {
            return null;
        }

        var mode = NormalizeAccessMode(rawMode ?? "unknown");
        var expiresAt =
            GetDateTimeOffset(access, "expiresAtUtc", "expiresAt", "expiration", "validUntil") ??
            (hasAccessObject ? GetDateTimeOffset(root, "expiresAt", "expiration", "validUntil") : null);

        return new HonuaSceneAccessEnvelope
        {
            Mode = mode,
            RefreshAfter = GetDateTimeOffset(access, "refreshAfterUtc", "refreshAfter", "refreshAt"),
            ExpiresAt = expiresAt,
            CorsMode = GetString(access, "corsMode", "cors"),
            Cache = ParseAccessCachePolicy(access),
            CustomHeadersAllowed = GetBool(access, "customHeadersAllowed", "headersAllowed", "allowCustomHeaders") ??
                string.Equals(mode, HonuaSceneAccessModes.Headers, StringComparison.OrdinalIgnoreCase),
            RevocationKey = GetString(access, "revocationKey", "revision", "serverRevision"),
        };
    }

    private static HonuaSceneAccessCachePolicy ParseAccessCachePolicy(JsonElement access)
    {
        if (!TryGetProperty(access, "cache", out var cache) || cache.ValueKind != JsonValueKind.Object)
        {
            return HonuaSceneAccessCachePolicy.Empty;
        }

        return new HonuaSceneAccessCachePolicy
        {
            Public = GetBool(cache, "public", "shared"),
            MaxAgeSeconds = GetInt(cache, "maxAgeSeconds", "maxAge"),
            StaleWhileRevalidateSeconds = GetInt(cache, "staleWhileRevalidateSeconds", "staleWhileRevalidate"),
            NoStore = GetBool(cache, "noStore", "no-store") ?? false,
        };
    }
}
