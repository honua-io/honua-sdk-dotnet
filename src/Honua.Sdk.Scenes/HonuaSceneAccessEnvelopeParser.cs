// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Scenes;

internal static class HonuaSceneAccessEnvelopeParser
{
    private const int MinPort = 1;
    private const int MaxPort = 65535;
    private const string DefaultHeaderTransportName = "X-Honua-Token";
    private const string DefaultQueryTransportName = "token";

    public static SceneAccessEnvelopeState Parse(JsonDocument document, SceneAccessEnvelopeRequest context)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);

        try
        {
            var root = HonuaSceneCatalogJsonParser.RequireObject(
                document.RootElement,
                "Scene access envelope response must be a JSON object.");

            var contractVersion = ValidateContractVersion(root);
            var sceneId = ValidateSceneId(root, context.SceneId);
            var token = HonuaSceneCatalogJsonParser.GetRequiredString(root, "token", "Scene access envelope is missing 'token'.");
            var (expiresAt, refreshAfter) = ParseTimestamps(root, context.UtcNow);
            var allowedMethods = ParseAllowedMethods(root);
            var scopes = ParseAssetScopes(root, context.EndpointUrl);
            var (selected, headerNames, queryNames) = ParseAndSelectTransport(root, context.Options);

            return new SceneAccessEnvelopeState(
                SceneId: sceneId,
                Token: token,
                ContractVersion: contractVersion,
                ExpiresAt: expiresAt,
                RefreshAfter: refreshAfter,
                AllowedMethods: allowedMethods,
                AssetScopes: scopes,
                SelectedTransport: selected,
                AllTransportHeaderNames: headerNames,
                AllTransportQueryNames: queryNames);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or FormatException)
        {
            throw SceneFailures.Invalid($"Scene access envelope validation failed: {ex.Message}", ex);
        }
    }

    private static string ValidateContractVersion(JsonElement root)
    {
        var version = HonuaSceneCatalogJsonParser.GetRequiredString(
            root,
            "contractVersion",
            "Scene access envelope is missing 'contractVersion'.");

        if (!string.Equals(version, HonuaSceneAccessSessionContractVersions.V202608V1, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Unsupported scene access envelope contract version '{version}'.");
        }

        return version;
    }

    private static string ValidateSceneId(JsonElement root, string expectedSceneId)
    {
        var sceneId = HonuaSceneCatalogJsonParser.GetRequiredString(
            root,
            "sceneId",
            "Scene access envelope is missing 'sceneId'.");

        if (!string.Equals(sceneId, expectedSceneId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Scene access envelope 'sceneId' does not match the requested scene.");
        }

        return sceneId;
    }

    private static (DateTimeOffset ExpiresAt, DateTimeOffset RefreshAfter) ParseTimestamps(
        JsonElement root,
        DateTimeOffset utcNow)
    {
        var expiresAt = HonuaSceneCatalogJsonParser.GetDateTimeOffset(root, "expiresAt")
            ?? throw new InvalidOperationException("Scene access envelope is missing a valid 'expiresAt' timestamp.");
        var refreshAfter = HonuaSceneCatalogJsonParser.GetDateTimeOffset(root, "refreshAfter")
            ?? throw new InvalidOperationException("Scene access envelope is missing a valid 'refreshAfter' timestamp.");

        if (expiresAt <= utcNow)
        {
            throw new InvalidOperationException("Scene access envelope is already expired.");
        }

        if (refreshAfter >= expiresAt)
        {
            throw new InvalidOperationException("Scene access envelope 'refreshAfter' must precede 'expiresAt'.");
        }

        return (expiresAt, refreshAfter);
    }

    private static string[] ParseAllowedMethods(JsonElement root)
    {
        if (!HonuaSceneCatalogJsonParser.TryGetProperty(root, "allowedMethods", out var methodsElement) ||
            methodsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Scene access envelope must include a non-empty 'allowedMethods' array.");
        }

        var methods = methodsElement.EnumerateArray()
            .Select(ParseHttpMethodToken)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (methods.Length == 0)
        {
            throw new InvalidOperationException("Scene access envelope 'allowedMethods' must contain at least one method.");
        }

        return methods;
    }

    private static string ParseHttpMethodToken(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException("Scene access envelope 'allowedMethods' entries must be strings.");
        }

        var method = item.GetString()?.Trim();
        if (string.IsNullOrEmpty(method) || !HonuaSceneUriSecurity.IsValidHttpToken(method))
        {
            throw new InvalidOperationException("Scene access envelope contains an invalid HTTP method token.");
        }

        return method.ToUpperInvariant();
    }

    private static HonuaSceneAssetScope[] ParseAssetScopes(JsonElement root, Uri endpointUrl)
    {
        if (!HonuaSceneCatalogJsonParser.TryGetProperty(root, "assetScopes", out var scopesElement) ||
            scopesElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Scene access envelope must include a non-empty 'assetScopes' array.");
        }

        var schemePolicy = endpointUrl.IsAbsoluteUri &&
            string.Equals(endpointUrl.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            ? ScopeSchemePolicy.RequireHttps
            : ScopeSchemePolicy.AllowHttpOrHttps;

        var scopes = scopesElement.EnumerateArray()
            .Select(item => ParseSingleScope(item, schemePolicy))
            .ToArray();

        if (scopes.Length == 0)
        {
            throw new InvalidOperationException("Scene access envelope 'assetScopes' must contain at least one scope.");
        }

        return scopes;
    }

    private static HonuaSceneAssetScope ParseSingleScope(JsonElement element, ScopeSchemePolicy schemePolicy)
    {
        var obj = HonuaSceneCatalogJsonParser.RequireObject(
            element,
            "Scene access envelope 'assetScopes' entries must be JSON objects.");

        var rawScheme = HonuaSceneCatalogJsonParser.GetRequiredString(obj, "scheme", "Asset scope is missing 'scheme'.");
        var scheme = HonuaSceneUriSecurity.ToAsciiLower(rawScheme.Trim());
        if (!HonuaSceneUriSecurity.IsHttpScheme(scheme))
        {
            throw new InvalidOperationException($"Unsupported asset scope scheme '{rawScheme}'.");
        }

        if (schemePolicy == ScopeSchemePolicy.RequireHttps &&
            !string.Equals(scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Asset scope cannot downgrade an HTTPS scene endpoint to HTTP.");
        }

        var rawHost = HonuaSceneCatalogJsonParser.GetRequiredString(obj, "host", "Asset scope is missing 'host'.");
        if (!HonuaSceneUriSecurity.TryNormalizeScopeHost(rawHost, out var normalizedHost))
        {
            throw new InvalidOperationException($"Invalid asset scope host '{rawHost}'.");
        }

        if (HonuaSceneClientOptions.RequiresHttpsForAuthentication(new UriBuilder(scheme, normalizedHost).Uri))
        {
            throw new InvalidOperationException("The scene access token is sent over HTTPS only, except to a loopback host.");
        }

        var port = ParseScopePort(obj);
        var rawPathPrefix = HonuaSceneCatalogJsonParser.GetRequiredString(obj, "pathPrefix", "Asset scope is missing 'pathPrefix'.");
        if (!HonuaSceneUriSecurity.TryNormalizeScopePathPrefix(rawPathPrefix, out var normalizedPathPrefix))
        {
            throw new InvalidOperationException($"Invalid asset scope pathPrefix '{rawPathPrefix}'.");
        }

        return new HonuaSceneAssetScope
        {
            Scheme = scheme,
            Host = normalizedHost,
            Port = port,
            PathPrefix = normalizedPathPrefix,
        };
    }

    private static int ParseScopePort(JsonElement obj)
    {
        if (!HonuaSceneCatalogJsonParser.TryGetProperty(obj, "port", out var portElement) ||
            portElement.ValueKind != JsonValueKind.Number ||
            !portElement.TryGetInt32(out var port) ||
            port is < MinPort or > MaxPort)
        {
            throw new InvalidOperationException("Asset scope 'port' must be an integer between 1 and 65535.");
        }

        return port;
    }

    private static (SceneCredentialTransportDescriptor Selected, string[] HeaderNames, string[] QueryNames) ParseAndSelectTransport(
        JsonElement root,
        HonuaSceneAssetSessionOptions options)
    {
        if (!HonuaSceneCatalogJsonParser.TryGetProperty(root, "transports", out var transportsElement) ||
            transportsElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Scene access envelope must include a non-empty 'transports' array.");
        }

        var headerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { DefaultHeaderTransportName };
        var queryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { DefaultQueryTransportName };
        var supported = CollectSupportedTransports(transportsElement, headerNames, queryNames);

        var selected = SelectTransport(supported, options)
            ?? throw new InvalidOperationException("Scene access envelope does not offer a supported credential transport.");

        return (selected, headerNames.ToArray(), queryNames.ToArray());
    }

    private static List<SceneCredentialTransportDescriptor> CollectSupportedTransports(
        JsonElement transportsElement,
        HashSet<string> headerNames,
        HashSet<string> queryNames)
    {
        var supported = new List<SceneCredentialTransportDescriptor>();
        foreach (var descriptor in transportsElement.EnumerateArray().Select(TryParseTransport))
        {
            if (descriptor is null)
            {
                continue;
            }

            if (descriptor.Kind == HonuaSceneCredentialTransportKind.Header)
            {
                headerNames.Add(descriptor.Name);
            }
            else
            {
                queryNames.Add(descriptor.Name);
            }

            supported.Add(descriptor);
        }

        return supported;
    }

    private static SceneCredentialTransportDescriptor? TryParseTransport(JsonElement item)
    {
        var obj = HonuaSceneCatalogJsonParser.RequireObject(
            item,
            "Scene access envelope 'transports' entries must be JSON objects.");

        if (!TryParseTransportKind(HonuaSceneCatalogJsonParser.GetOptionalString(obj, "kind"), out var kind))
        {
            return null;
        }

        var name = HonuaSceneCatalogJsonParser.GetOptionalString(obj, "name")?.Trim();
        var valueTemplate = HonuaSceneCatalogJsonParser.GetOptionalString(obj, "valueTemplate");
        if (string.IsNullOrEmpty(name) ||
            string.IsNullOrEmpty(valueTemplate) ||
            !valueTemplate.Contains("{token}", StringComparison.Ordinal) ||
            valueTemplate.Any(char.IsControl))
        {
            return null;
        }

        var validName = kind == HonuaSceneCredentialTransportKind.Header
            ? HonuaSceneUriSecurity.IsValidHttpToken(name)
            : IsValidQueryParameterName(name);

        return validName
            ? new SceneCredentialTransportDescriptor(kind, name, valueTemplate, HonuaSceneCatalogJsonParser.GetBool(obj, "preferred") ?? false)
            : null;
    }

    private static bool TryParseTransportKind(string? rawKind, out HonuaSceneCredentialTransportKind kind)
    {
        if (string.Equals(rawKind, "header", StringComparison.OrdinalIgnoreCase))
        {
            kind = HonuaSceneCredentialTransportKind.Header;
            return true;
        }

        if (string.Equals(rawKind, "query", StringComparison.OrdinalIgnoreCase))
        {
            kind = HonuaSceneCredentialTransportKind.Query;
            return true;
        }

        kind = default;
        return false;
    }

    private static SceneCredentialTransportDescriptor? SelectTransport(
        List<SceneCredentialTransportDescriptor> supported,
        HonuaSceneAssetSessionOptions options)
    {
        if (options.PreferredTransport is { } forcedKind)
        {
            if (forcedKind == HonuaSceneCredentialTransportKind.Query && !options.AllowQueryTransportFallback)
            {
                throw new InvalidOperationException("Query credential transport was requested while AllowQueryTransportFallback is false.");
            }

            return PickBestTransport(supported, forcedKind);
        }

        var header = PickBestTransport(supported, HonuaSceneCredentialTransportKind.Header);
        return header ?? (options.AllowQueryTransportFallback
            ? PickBestTransport(supported, HonuaSceneCredentialTransportKind.Query)
            : null);
    }

    private static SceneCredentialTransportDescriptor? PickBestTransport(
        List<SceneCredentialTransportDescriptor> candidates,
        HonuaSceneCredentialTransportKind kind)
        => candidates.FirstOrDefault(candidate => candidate.Kind == kind && candidate.Preferred)
            ?? candidates.FirstOrDefault(candidate => candidate.Kind == kind);

    private static bool IsValidQueryParameterName(string name)
        => !string.IsNullOrEmpty(name) &&
            !name.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '=' or '&' or '?' or '#');

    private enum ScopeSchemePolicy
    {
        AllowHttpOrHttps,
        RequireHttps,
    }
}
