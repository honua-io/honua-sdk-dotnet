// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.VersionManagement;

/// <summary>Typed HTTP client for the Honua GeoServices <c>VersionManagementServer</c> branch-versioning API.</summary>
public sealed partial class HonuaVersionManagementClient : IHonuaVersionManagementClient
{
    private const long MaxJsonResponseBytes = 16L * 1024 * 1024;
    private readonly HttpClient _http;

    /// <summary>Initializes a new instance of <see cref="HonuaVersionManagementClient"/>.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaVersionManagementClient(HttpClient httpClient)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <summary>Gets service-level metadata and capabilities for <c>VersionManagementServer</c>.</summary>
    public Task<VersionManagementServiceInfo> GetServiceInfoAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<VersionManagementServiceInfo>(
                $"{BuildBasePath(serviceId)}?f=json",
                VersionManagementJsonContext.Default.VersionManagementServiceInfo,
                "service info"),
            cancellationToken);

    /// <summary>Lists branch versions visible to the caller.</summary>
    public Task<VersionListResponse> ListVersionsAsync(
        string serviceId,
        CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<VersionListResponse>(
                $"{BuildBasePath(serviceId)}/versions?f=json",
                VersionManagementJsonContext.Default.VersionListResponse,
                "version list"),
            cancellationToken);

    /// <summary>Lists DEFAULT and branch version summaries, optionally filtered by owner.</summary>
    public Task<VersionInfosResponse> GetVersionInfosAsync(
        string serviceId,
        string? ownerFilter = null,
        CancellationToken cancellationToken = default)
    {
        var query = string.IsNullOrWhiteSpace(ownerFilter)
            ? "?f=json"
            : $"?f=json&ownerFilter={Uri.EscapeDataString(ownerFilter.Trim())}";
        return GetJsonAsync(
            new JsonRequest<VersionInfosResponse>(
                $"{BuildBasePath(serviceId)}/versionInfos{query}",
                VersionManagementJsonContext.Default.VersionInfosResponse,
                "version infos"),
            cancellationToken);
    }

    /// <summary>Gets metadata for a single branch version by GUID.</summary>
    public Task<VersionInfo> GetVersionAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => GetJsonAsync(
            new JsonRequest<VersionInfo>(
                $"{BuildVersionPath(serviceId, versionGuid)}?f=json",
                VersionManagementJsonContext.Default.VersionInfo,
                "version info"),
            cancellationToken);

    /// <summary>Creates a new branch version.</summary>
    public Task<CreateVersionResponse> CreateVersionAsync(
        string serviceId,
        CreateVersionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.VersionName, nameof(request));

        var parameters = new (string Key, string? Value)[]
        {
            ("f", "json"),
            ("versionName", request.VersionName.Trim()),
            ("accessPermission", request.AccessPermission is { } access ? AccessToWire(access) : null),
            ("description", request.Description),
        };

        return PostFormJsonAsync(
            new JsonRequest<CreateVersionResponse>(
                $"{BuildBasePath(serviceId)}/create",
                VersionManagementJsonContext.Default.CreateVersionResponse,
                "create version"),
            parameters,
            cancellationToken);
    }

    /// <summary>Deletes a branch version by GUID.</summary>
    public Task<VersionMomentResponse> DeleteVersionAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostVersionActionAsync($"{BuildVersionPath(serviceId, versionGuid)}/delete", "delete", cancellationToken);

    /// <summary>Deletes a branch version by owner-qualified or bare name.</summary>
    public Task<VersionMomentResponse> DeleteVersionByNameAsync(
        string serviceId,
        string versionName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(versionName);
        var parameters = new (string Key, string? Value)[]
        {
            ("f", "json"),
            ("versionName", versionName.Trim()),
        };

        return PostFormJsonAsync(
            new JsonRequest<VersionMomentResponse>(
                $"{BuildBasePath(serviceId)}/delete",
                VersionManagementJsonContext.Default.VersionMomentResponse,
                "delete version"),
            parameters,
            cancellationToken);
    }

    /// <summary>Alters a branch version's name, access level, or description.</summary>
    public Task<VersionMomentResponse> AlterVersionAsync(
        VersionTarget target,
        AlterVersionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parameters = new (string Key, string? Value)[]
        {
            ("f", "json"),
            ("versionName", request.VersionName),
            ("accessPermission", request.AccessPermission is { } access ? AccessToWire(access) : null),
            ("description", request.Description),
        };

        return PostFormJsonAsync(
            new JsonRequest<VersionMomentResponse>(
                $"{BuildVersionPath(target.ServiceId, target.VersionGuid)}/alter",
                VersionManagementJsonContext.Default.VersionMomentResponse,
                "alter version"),
            parameters,
            cancellationToken);
    }

    /// <summary>Begins a read session on a branch version and returns its branch moment.</summary>
    public Task<VersionMomentResponse> StartReadingAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostVersionActionAsync($"{BuildVersionPath(serviceId, versionGuid)}/startReading", "startReading", cancellationToken);

    /// <summary>Ends a read session on a branch version.</summary>
    public Task<VersionMomentResponse> StopReadingAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostVersionActionAsync($"{BuildVersionPath(serviceId, versionGuid)}/stopReading", "stopReading", cancellationToken);

    /// <summary>Begins an edit session on a branch version and returns its branch moment.</summary>
    public Task<VersionMomentResponse> StartEditingAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostVersionActionAsync($"{BuildVersionPath(serviceId, versionGuid)}/startEditing", "startEditing", cancellationToken);

    /// <summary>Ends an edit session on a branch version.</summary>
    public Task<VersionMomentResponse> StopEditingAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
        => PostVersionActionAsync($"{BuildVersionPath(serviceId, versionGuid)}/stopEditing", "stopEditing", cancellationToken);

    /// <summary>Opens an <see cref="IAsyncDisposable"/> read session that automatically calls <see cref="StopReadingAsync"/> on disposal.</summary>
    public async Task<VersionReadSession> BeginReadSessionAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
    {
        var response = EnsureStarted(await StartReadingAsync(serviceId, versionGuid, cancellationToken).ConfigureAwait(false));
        return new VersionReadSession(new VersionSessionContext(this, serviceId, versionGuid, response.Moment));
    }

    /// <summary>Opens an <see cref="IAsyncDisposable"/> edit session that automatically calls <see cref="StopEditingAsync"/> on disposal.</summary>
    public async Task<VersionEditSession> BeginEditSessionAsync(
        string serviceId,
        string versionGuid,
        CancellationToken cancellationToken = default)
    {
        var response = EnsureStarted(await StartEditingAsync(serviceId, versionGuid, cancellationToken).ConfigureAwait(false));
        return new VersionEditSession(new VersionSessionContext(this, serviceId, versionGuid, response.Moment));
    }

    private Task<VersionMomentResponse> PostVersionActionAsync(
        string path,
        string action,
        CancellationToken cancellationToken)
        => PostFormJsonAsync(
            new JsonRequest<VersionMomentResponse>(path, VersionManagementJsonContext.Default.VersionMomentResponse, action),
            [("f", "json")],
            cancellationToken);

    private static VersionMomentResponse EnsureStarted(VersionMomentResponse response)
        => response.Success ? response : throw GeoServicesHttp.WriteJson.Invalid("The server did not start the version session.");

    private static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        if (!response.IsSuccessStatusCode || !DescribesAJob(body))
        {
            GeoServicesHttp.EnsureSuccess(response, body);
        }
    }

    // The "error" of a job is the text that explains why the job failed, not a failure of the request.
    private static bool DescribesAJob(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("jobId", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<T> GetJsonAsync<T>(JsonRequest<T> spec, CancellationToken cancellationToken)
    {
        var uri = GeoServicesHttp.CreateRequestUri(spec.Path);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return GeoServicesHttp.Json.Read(body, spec.TypeInfo, $"VersionManagementServer {spec.Label}");
    }

    private async Task<T> PostFormJsonAsync<T>(
        JsonRequest<T> spec,
        IEnumerable<(string Key, string? Value)> parameters,
        CancellationToken cancellationToken)
    {
        var pairs = parameters
            .Where(static p => p.Value is not null)
            .Select(static p => new KeyValuePair<string, string>(p.Key, p.Value!));
        var uri = GeoServicesHttp.CreateRequestUri(spec.Path);
        using var content = new FormUrlEncodedContent(pairs);
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
        using var response = await _http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, MaxJsonResponseBytes, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return GeoServicesHttp.WriteJson.Read(body, spec.TypeInfo, $"VersionManagementServer {spec.Label}");
    }

    private static string BuildBasePath(string serviceId)
        => GeoServicesHttp.BuildServicePath(serviceId, "VersionManagementServer");

    private static string BuildVersionPath(string serviceId, string versionGuid)
        => $"{BuildBasePath(serviceId)}/versions/{NormalizeGuidSegment(versionGuid, nameof(versionGuid))}";

    private static string NormalizeGuidSegment(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Identifier is required.", paramName);
        }

        var trimmed = value.Trim();
        return Guid.TryParse(trimmed, out var parsed)
            ? parsed.ToString("D")
            : HonuaPathSegment.Escape(trimmed, paramName);
    }

    private static string AccessToWire(VersionAccessLevel access) => access switch
    {
        VersionAccessLevel.Private => "private",
        VersionAccessLevel.Protected => "protected",
        VersionAccessLevel.Public => "public",
        _ => throw new ArgumentOutOfRangeException(nameof(access), access, "Unsupported version access level."),
    };

    private readonly record struct JsonRequest<T>(string Path, JsonTypeInfo<T> TypeInfo, string Label);
}
