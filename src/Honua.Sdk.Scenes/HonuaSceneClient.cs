// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Scenes;

/// <summary>Client for Honua scene metadata discovery and render endpoint resolution.</summary>
public sealed partial class HonuaSceneClient : IHonuaSceneClient
{
    private readonly HttpClient _http;
    private readonly HonuaSceneClientOptions _options;

    /// <summary>Initializes a new instance of the <see cref="HonuaSceneClient"/> class.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaSceneClient(HttpClient httpClient, IOptions<HonuaSceneClientOptions> options)
        : this(httpClient, GetOptionsValue(options))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaSceneClient"/> class.</summary>
    public HonuaSceneClient(HttpClient httpClient, HonuaSceneClientOptions options)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<HonuaSceneSummary>> ListScenesAsync(
        HonuaSceneListRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        request ??= new HonuaSceneListRequest();
        var query = new Dictionary<string, string?>
        {
            ["f"] = request.ResponseFormat,
            ["capabilities"] = JoinCsv(request.Capabilities),
            ["includeDisabled"] = FormatBoolean(request.IncludeDisabled),
        };
        AddAdditionalParameters(query, request.AdditionalParameters);

        using var response = await SendJsonAsync(ScenePath(), query, cancellationToken).ConfigureAwait(false);

        return HonuaSceneJsonParser.ParseSceneList(response);
    }

    /// <inheritdoc />
    public async Task<HonuaSceneMetadata> GetSceneAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        var resolvedSceneId = RequireSceneId(sceneId);
        using var response = await SendJsonAsync(
            ScenePath(resolvedSceneId),
            new Dictionary<string, string?> { ["f"] = "json" },
            cancellationToken).ConfigureAwait(false);

        return HonuaSceneJsonParser.ParseSceneMetadata(response);
    }

    /// <inheritdoc />
    public async Task<HonuaSceneResolution> ResolveSceneAsync(
        string sceneId,
        HonuaSceneResolveRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var resolvedSceneId = RequireSceneId(sceneId);
        request ??= new HonuaSceneResolveRequest();
        var query = new Dictionary<string, string?>
        {
            ["f"] = request.ResponseFormat,
            ["capabilities"] = JoinCsv(request.RequiredCapabilities),
            ["includeTerrain"] = FormatBoolean(request.IncludeTerrain),
        };
        AddAdditionalParameters(query, request.AdditionalParameters);

        using var response = await SendJsonAsync(ScenePath(resolvedSceneId, "resolve"), query, cancellationToken).ConfigureAwait(false);

        var resolution = HonuaSceneJsonParser.ParseSceneResolution(response, resolvedSceneId);
        EnsureCapabilities(resolution.SceneId, resolution.Capabilities, request.RequiredCapabilities);
        return resolution;
    }

    private string ScenePath(params string[] segments)
    {
        var basePath = string.IsNullOrWhiteSpace(_options.SceneApiPath)
            ? "/api/scenes"
            : _options.SceneApiPath;

        var path = basePath.AsSpan().StartsWith("/", StringComparison.Ordinal) ? basePath : $"/{basePath}";
        var escapedSegments = segments
            .Where(segment => !string.IsNullOrWhiteSpace(segment))
            .Select(segment => "/" + HonuaPathSegment.Escape(segment, nameof(segments)));

        return path.TrimEnd('/') + string.Concat(escapedSegments);
    }

    private static string RequireSceneId(string sceneId)
    {
        if (string.IsNullOrWhiteSpace(sceneId))
        {
            throw new ArgumentException("Scene id is required.", nameof(sceneId));
        }

        var trimmed = sceneId.Trim();
        _ = HonuaPathSegment.Escape(trimmed, nameof(sceneId));
        return trimmed;
    }

    private static void EnsureCapabilities(
        string sceneId,
        IReadOnlyList<string> availableCapabilities,
        IReadOnlyList<string>? requiredCapabilities)
    {
        if (requiredCapabilities is not { Count: > 0 })
        {
            return;
        }

        var available = new HashSet<string>(availableCapabilities, StringComparer.OrdinalIgnoreCase);
        var missing = requiredCapabilities
            .Where(capability => !string.IsNullOrWhiteSpace(capability))
            .Where(capability => !available.Contains(capability))
            .ToArray();

        if (missing.Length > 0)
        {
            throw new HonuaSceneException(
                $"Scene '{sceneId}' does not expose required capability: {string.Join(", ", missing)}.");
        }
    }

    private async Task<JsonDocument> SendJsonAsync(
        string relativePath,
        IReadOnlyDictionary<string, string?>? query,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildUri(relativePath, query));
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var raw = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaSceneException(
                response.StatusCode,
                $"Honua scene request failed with status {(int)response.StatusCode} {response.ReasonPhrase}",
                raw);
        }

        try
        {
            return JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw);
        }
        catch (JsonException ex)
        {
            throw new HonuaSceneException("Honua scene request returned invalid JSON.", ex);
        }
    }

    private static Uri BuildUri(string relativePath, IReadOnlyDictionary<string, string?>? query)
    {
        var path = string.IsNullOrWhiteSpace(relativePath) ? "/" : relativePath;
        var queryString = BuildQueryString(query);
        return new Uri($"{path}{queryString}", UriKind.RelativeOrAbsolute);
    }

    private static string BuildQueryString(IReadOnlyDictionary<string, string?>? query)
    {
        if (query is not { Count: > 0 })
        {
            return string.Empty;
        }

        var pairs = query
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}")
            .ToArray();

        return pairs.Length == 0 ? string.Empty : $"?{string.Join('&', pairs)}";
    }

    private static HonuaSceneClientOptions GetOptionsValue(IOptions<HonuaSceneClientOptions> options)
        => options?.Value ?? throw new ArgumentNullException(nameof(options));

    private static string? FormatBoolean(bool? value)
        => value.HasValue ? FormatBoolean(value.Value) : null;

    private static string FormatBoolean(bool value)
        => value ? "true" : "false";

    private static string? JoinCsv(IReadOnlyList<string>? values)
        => values is { Count: > 0 }
            ? string.Join(',', values.Where(value => !string.IsNullOrWhiteSpace(value)))
            : null;

    private static void AddAdditionalParameters(
        Dictionary<string, string?> query,
        IReadOnlyDictionary<string, string?>? additionalParameters)
    {
        if (additionalParameters is null)
        {
            return;
        }

        foreach (var (key, value) in additionalParameters)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                query[key] = value;
            }
        }
    }
}
