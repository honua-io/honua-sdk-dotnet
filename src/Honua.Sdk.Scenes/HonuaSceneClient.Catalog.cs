// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.RegularExpressions;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Scenes;

public sealed partial class HonuaSceneClient
{
    /// <summary>Lists scenes using the canonical discovery contract (<c>GET /api/scenes</c>).</summary>
    public async Task<IReadOnlyList<HonuaSceneCatalogSummary>> ListSceneCatalogAsync(
        HonuaSceneCatalogListRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        request ??= new HonuaSceneCatalogListRequest();
        var query = new Dictionary<string, string?>
        {
            ["capabilities"] = JoinCsv(request.Capabilities),
            ["servingFormat"] = request.ServingFormat,
            ["contentKind"] = request.ContentKind,
            ["includeDisabled"] = FormatBoolean(request.IncludeDisabled),
        };
        AddAdditionalParameters(query, request.AdditionalParameters);

        using var response = await SendJsonAsync(ScenePath(), query, cancellationToken).ConfigureAwait(false);
        return HonuaSceneCatalogJsonParser.ParseSceneCatalogList(response);
    }

    /// <summary>Fetches canonical, credential-free scene metadata from <c>GET /api/scenes/{sceneId}</c>.</summary>
    public Task<HonuaSceneCatalogMetadata> GetSceneCatalogAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
        => GetSceneCatalogMetadataAsync(sceneId, cancellationToken);

    /// <summary>Fetches canonical, credential-free scene metadata from <c>GET /api/scenes/{sceneId}</c>.</summary>
    public async Task<HonuaSceneCatalogMetadata> GetSceneCatalogMetadataAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
    {
        var resolvedSceneId = RequireSceneId(sceneId);
        using var response = await SendJsonAsync(ScenePath(resolvedSceneId), query: null, cancellationToken).ConfigureAwait(false);
        return HonuaSceneCatalogJsonParser.ParseSceneCatalogMetadata(response);
    }

    /// <summary>Resolves canonical, credential-free runtime endpoints from <c>GET /api/scenes/{sceneId}/resolve</c>.</summary>
    public async Task<HonuaSceneCatalogResolution> ResolveSceneCatalogAsync(
        string sceneId,
        HonuaSceneCatalogResolveRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var resolvedSceneId = RequireSceneId(sceneId);
        request ??= new HonuaSceneCatalogResolveRequest();
        var query = new Dictionary<string, string?>
        {
            ["capabilities"] = JoinCsv(request.RequiredCapabilities),
        };
        AddAdditionalParameters(query, request.AdditionalParameters);

        using var response = await SendJsonAsync(ScenePath(resolvedSceneId, "resolve"), query, cancellationToken).ConfigureAwait(false);
        var resolution = HonuaSceneCatalogJsonParser.ParseSceneCatalogResolution(response);
        EnsureCapabilities(resolution.SceneId, resolution.Capabilities, request.RequiredCapabilities);
        return resolution;
    }

    /// <summary>Creates an opaque, non-serializable asset session bound to a protected resolved endpoint.</summary>
    public HonuaSceneAssetSession CreateAssetSession(
        string sceneId,
        HonuaSceneResolvedEndpoint endpoint,
        HonuaSceneAssetSessionOptions? options = null)
    {
        var resolvedSceneId = RequireSceneId(sceneId);
        ArgumentNullException.ThrowIfNull(endpoint);

        if (!endpoint.RequiresAuthentication || endpoint.AccessSession is null)
        {
            throw SceneFailures.Rejected(
                $"Resolved endpoint '{endpoint.EndpointFormat}' for scene '{resolvedSceneId}' does not advertise a protected access-session affordance.");
        }

        var resolvedOptions = options ?? new HonuaSceneAssetSessionOptions();
        var binding = new SceneAccessEnvelopeRequest(
            resolvedSceneId,
            endpoint.AccessSession,
            ResolveAbsoluteUri(endpoint.Url, "endpoint URL"),
            (resolvedOptions.TimeProvider ?? TimeProvider.System).GetUtcNow(),
            resolvedOptions);

        return new HonuaSceneAssetSession(binding, AcquireAccessEnvelopeAsync);
    }

    /// <summary>Creates an opaque, non-serializable asset session bound to a protected endpoint from a resolution.</summary>
    public HonuaSceneAssetSession CreateAssetSession(
        HonuaSceneCatalogResolution resolution,
        HonuaSceneResolvedEndpoint endpoint,
        HonuaSceneAssetSessionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        return CreateAssetSession(resolution.SceneId, endpoint, options);
    }

    /// <summary>Opens an opaque asset session for a protected endpoint and acquires an initial access envelope.</summary>
    public Task<HonuaSceneAssetSession> OpenAssetSessionAsync(
        string sceneId,
        HonuaSceneResolvedEndpoint endpoint,
        CancellationToken cancellationToken = default)
        => OpenSessionCoreAsync(CreateAssetSession(sceneId, endpoint), cancellationToken);

    /// <summary>Opens an opaque asset session for a protected endpoint from a resolution and acquires an initial envelope.</summary>
    public Task<HonuaSceneAssetSession> OpenAssetSessionAsync(
        HonuaSceneCatalogResolution resolution,
        HonuaSceneResolvedEndpoint endpoint,
        CancellationToken cancellationToken = default)
        => OpenSessionCoreAsync(CreateAssetSession(resolution, endpoint), cancellationToken);

    IHonuaSceneAssetSession IHonuaSceneClient.CreateAssetSession(
        string sceneId,
        HonuaSceneResolvedEndpoint endpoint,
        HonuaSceneAssetSessionOptions? options)
        => CreateAssetSession(sceneId, endpoint, options);

    IHonuaSceneAssetSession IHonuaSceneClient.CreateAssetSession(
        HonuaSceneCatalogResolution resolution,
        HonuaSceneResolvedEndpoint endpoint,
        HonuaSceneAssetSessionOptions? options)
        => CreateAssetSession(resolution, endpoint, options);

    async Task<IHonuaSceneAssetSession> IHonuaSceneClient.OpenAssetSessionAsync(
        string sceneId,
        HonuaSceneResolvedEndpoint endpoint,
        CancellationToken cancellationToken)
        => await OpenAssetSessionAsync(sceneId, endpoint, cancellationToken).ConfigureAwait(false);

    async Task<IHonuaSceneAssetSession> IHonuaSceneClient.OpenAssetSessionAsync(
        HonuaSceneCatalogResolution resolution,
        HonuaSceneResolvedEndpoint endpoint,
        CancellationToken cancellationToken)
        => await OpenAssetSessionAsync(resolution, endpoint, cancellationToken).ConfigureAwait(false);

    private static async Task<HonuaSceneAssetSession> OpenSessionCoreAsync(
        HonuaSceneAssetSession session,
        CancellationToken cancellationToken)
    {
        try
        {
            _ = await session.EnsureAccessAsync(cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<SceneAccessEnvelopeState> AcquireAccessEnvelopeAsync(
        SceneAccessEnvelopeRequest context,
        CancellationToken cancellationToken)
    {
        var requestUri = ResolveAbsoluteUri(context.Affordance.Href, "access-session affordance");
        var method = new HttpMethod(context.Affordance.Method.ToUpperInvariant());

        using var request = new HttpRequestMessage(method, requestUri);
        using var response = await _rest.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var raw = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var sanitizedBody = SanitizeErrorResponseBody(raw);
            throw new HonuaHttpException(
                HttpProblemResponse.Explain(response, sanitizedBody, "Honua scene access-envelope request failed"),
                HonuaHttpFailure.FromResponse(response, sanitizedBody));
        }

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
            return HonuaSceneAccessEnvelopeParser.Parse(document, context);
        }
        catch (JsonException ex)
        {
            throw SceneFailures.Invalid("Honua scene access-envelope request returned invalid JSON.", ex);
        }
    }

    private Uri ResolveAbsoluteUri(Uri candidate, string label)
    {
        if (candidate.IsAbsoluteUri)
        {
            return candidate;
        }

        var baseAddress = _http.BaseAddress ?? _options.BaseAddress;
        if (baseAddress is null || !baseAddress.IsAbsoluteUri || !Uri.TryCreate(baseAddress, candidate, out var resolved))
        {
            throw SceneFailures.Misconfigured($"Relative scene {label} requires an absolute HttpClient or options BaseAddress.");
        }

        return resolved;
    }

    private static string? SanitizeErrorResponseBody(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (OtherSecretMember().IsMatch(raw))
        {
            return "[redacted]";
        }

        var tokens = TokenMember().Matches(raw);
        if (tokens.Count == 0)
        {
            return raw;
        }

        // An escaped, cut off or nested token can also stand elsewhere in the body in another spelling.
        return raw.Contains('\\', StringComparison.Ordinal) || tokens.Any(static token => !token.Groups["value"].Success && !token.Groups["none"].Success)
            ? "[redacted]"
            : tokens.OrderByDescending(static token => token.Groups["value"].Length).Aggregate(raw, static (text, token) => HonuaSceneUriSecurity.ScrubSecret(text, token.Groups["value"].Value)!);
    }

    [GeneratedRegex("""\"token"(?:\s*:\s*(?:"(?<value>[^"]*)"|(?<none>null)))?""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TokenMember();

    [GeneratedRegex("""\"(?!token")[^"]*(?:token|secret|password|credential|cookie|bearer|jwt|sig|api[_-]?key|authorization)[^"]*"\s*:|\?[^"\s]*=""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherSecretMember();
}
