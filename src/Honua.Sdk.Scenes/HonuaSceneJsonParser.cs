// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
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
            var tileset = ParseEndpoint(root, EndpointSpec.Tileset, access);
            var terrain = ParseEndpoint(root, EndpointSpec.Terrain, access);
            var endpoints = ParseEndpointArray(root, access)
                .Concat(
                    new[] { tileset, terrain }
                        .Where(endpoint => endpoint is not null)
                        .Cast<HonuaSceneEndpoint>())
                .DistinctBy(endpoint => $"{endpoint.Kind}\n{endpoint.Url}")
                .ToArray();
            if (endpoints.Length == 0 && IsNoResolution(root))
            {
                throw NoResolution(root, fallbackSceneId);
            }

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

    private static bool IsNoResolution(JsonElement root) =>
        GetString(root, "sceneId", "id") is null || (TryGetProperty(root, "error", out var error) && ServerExplanation.IsError(error));

    private static HonuaHttpException NoResolution(JsonElement root, string sceneId)
    {
        var body = SceneRefusal.ReadExplanation(root.GetRawText());
        var reason = ServerExplanation.In(body);
        return new HonuaHttpException(
            reason is null
                ? $"The answer for scene '{sceneId}' names neither a scene nor an endpoint."
                : $"The server did not resolve scene '{sceneId}': {reason}",
            HonuaHttpFailure.InvalidResponse(body));
    }

    private static HonuaSceneSummary ParseSceneSummary(JsonElement element)
    {
        var id = GetString(element, "id", "sceneId")
            ?? throw new InvalidOperationException("Scene item is missing an id.");
        var access = ParseAccessEnvelope(element);
        var tileset = ParseEndpoint(element, EndpointSpec.Tileset, access);
        var terrain = ParseEndpoint(element, EndpointSpec.Terrain, access);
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
        var tileset = ParseEndpoint(element, EndpointSpec.Tileset, access);
        var terrain = ParseEndpoint(element, EndpointSpec.Terrain, access);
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
        EndpointSpec spec,
        HonuaSceneAccessEnvelope? inheritedAccess)
    {
        var defaults = new EndpointDefaults
        {
            Kind = spec.DefaultKind,
            RequiresAuthentication = ParseAuth(root).RequiresAuthentication,
            Access = inheritedAccess,
        };

        if (TryGetProperty(root, spec.ObjectPropertyName, out var endpoint) && endpoint.ValueKind == JsonValueKind.Object)
        {
            return ParseEndpointObject(endpoint, defaults);
        }

        if (TryGetProperty(root, "endpoints", out var endpoints) &&
            endpoints.ValueKind == JsonValueKind.Object &&
            TryGetProperty(endpoints, spec.ObjectPropertyName, out endpoint) &&
            endpoint.ValueKind == JsonValueKind.Object)
        {
            return ParseEndpointObject(endpoint, defaults);
        }

        var url = GetUri(root, spec.UrlPropertyName);
        if (url is null)
        {
            return null;
        }

        return new HonuaSceneEndpoint
        {
            Kind = spec.DefaultKind,
            Url = url,
            MediaType = spec.DefaultKind == HonuaSceneCapabilities.ThreeDimensionalTiles
                ? "application/json"
                : null,
            Format = spec.DefaultKind,
            RequiresAuthentication = defaults.RequiresAuthentication,
            Access = inheritedAccess,
        };
    }

    private static HonuaSceneEndpoint ParseEndpointObject(JsonElement endpoint, EndpointDefaults defaults)
    {
        var url = GetUri(endpoint, "url", "href")
            ?? throw new InvalidOperationException($"Scene endpoint '{defaults.Kind}' is missing a url.");
        var access = ParseAccessEnvelope(endpoint) ?? defaults.Access;

        return new HonuaSceneEndpoint
        {
            Kind = GetString(endpoint, "kind", "type") ?? defaults.Kind,
            Url = url,
            MediaType = GetString(endpoint, "mediaType", "contentType"),
            Format = GetString(endpoint, "format") ?? defaults.Kind,
            RequiresAuthentication = GetBool(endpoint, "requiresAuthentication", "requiresAuth") ?? defaults.RequiresAuthentication,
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
                new EndpointDefaults
                {
                    Kind = GetString(endpoint, "kind", "type") ?? "resource",
                    RequiresAuthentication = inheritedRequiresAuthentication,
                    Access = inheritedAccess,
                }))
            .ToArray();
    }

    private readonly record struct EndpointSpec(string DefaultKind, string ObjectPropertyName, string UrlPropertyName)
    {
        public static readonly EndpointSpec Tileset = new(HonuaSceneCapabilities.ThreeDimensionalTiles, "tileset", "tilesetUrl");
        public static readonly EndpointSpec Terrain = new(HonuaSceneCapabilities.Terrain, "terrain", "terrainUrl");
    }

    private readonly record struct EndpointDefaults
    {
        public required string Kind { get; init; }
        public bool RequiresAuthentication { get; init; }
        public HonuaSceneAccessEnvelope? Access { get; init; }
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
                foreach (var property in value.EnumerateObject().Where(property => property.Value.ValueKind != JsonValueKind.False))
                {
                    AddCapability(capabilities, property.Name);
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
            (isPublic.HasValue && !isPublic.Value);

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
