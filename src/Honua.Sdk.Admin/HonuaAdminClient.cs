// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

/// <summary>HTTP client implementation for the Honua Admin REST API.</summary>
public sealed partial class HonuaAdminClient : IHonuaAdminClient, IHonuaAdminApiKeysClient
{
    private const string ApiPrefix = "/api/v1/admin";

    private readonly HttpClient _http;

    /// <summary>Initializes a new instance of the <see cref="HonuaAdminClient"/> class.</summary>
    public HonuaAdminClient(HttpClient httpClient)
    {
        _http = httpClient;
    }

    /// <inheritdoc />
    public async Task<MetadataResource> UpdateMetadataResourceAsync(string kind, string ns, string name, MetadataResource resource, string? ifMatch = null, CancellationToken cancellationToken = default)
        => (await UpdateMetadataResourceWithResponseAsync(kind, ns, name, resource, ifMatch, cancellationToken).ConfigureAwait(false)).Resource;

    /// <inheritdoc />
    public Task<MetadataResourceResponse> UpdateMetadataResourceWithResponseAsync(string kind, string ns, string name, MetadataResource resource, string? ifMatch = null, CancellationToken cancellationToken = default)
        => SendMetadataResourceAsync(
            $"{ApiPrefix}/metadata/resources/{HonuaPathSegment.Escape(kind, nameof(kind))}/{HonuaPathSegment.Escape(ns, nameof(ns))}/{HonuaPathSegment.Escape(name, nameof(name))}",
            HttpMethod.Put,
            resource,
            ifMatch,
            operation: "UpdateMetadataResource",
            cancellationToken);

    /// <inheritdoc />
    public async Task DeleteMetadataResourceAsync(string kind, string ns, string name, string? ifMatch = null, CancellationToken cancellationToken = default)
    {
        var url = $"{ApiPrefix}/metadata/resources/{HonuaPathSegment.Escape(kind, nameof(kind))}/{HonuaPathSegment.Escape(ns, nameof(ns))}/{HonuaPathSegment.Escape(name, nameof(name))}";
        using var request = new HttpRequestMessage(HttpMethod.Delete, CreateRequestUri(url));

        if (!string.IsNullOrEmpty(ifMatch))
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);
    }

    private async Task<MetadataResourceResponse> SendMetadataResourceAsync(
        string url,
        HttpMethod method,
        MetadataResource resource,
        string? ifMatch,
        string operation,
        CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(resource, HonuaAdminJsonContext.Default.MetadataResource);
        using var request = new HttpRequestMessage(method, CreateRequestUri(url)) { Content = content };

        if (!string.IsNullOrEmpty(ifMatch))
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        var (body, etag) = await SendWithETagAsync(request, cancellationToken).ConfigureAwait(false);

        var envelope = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.ApiResponseMetadataResource);
        var responseResource = envelope?.Data ?? throw new HonuaAdminOperationException("Server returned null response.", operation);
        return new MetadataResourceResponse
        {
            Resource = responseResource,
            ETag = etag
        };
    }

    /// <inheritdoc />
    public async Task<PublishedLayerSummary> SetLayerEnabledAsync(string connectionId, int layerId, bool enabled, string? serviceName = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var query = BuildQuery(("serviceName", serviceName));
        var body = new LayerEnabledRequest { Enabled = enabled };
        var data = await PutAsync<PublishedLayerSummary>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/{layerId}/enabled{query}",
            body,
            HonuaAdminJsonContext.Default.LayerEnabledRequest,
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerSummary,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null response.", "SetLayerEnabled");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PublishedLayerSummary>> SetServiceLayersEnabledAsync(string connectionId, bool enabled, string? serviceName = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var query = BuildQuery(("serviceName", serviceName));
        var body = new LayerEnabledRequest { Enabled = enabled };
        var data = await PutAsync<PublishedLayerSummary[]>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/enabled{query}",
            body,
            HonuaAdminJsonContext.Default.LayerEnabledRequest,
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerSummaryArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? [];
    }

    /// <summary>
    /// Scans a supported source environment and returns the migration source inventory artifact.
    /// </summary>
    /// <param name="request">
    /// The migration inventory scan request. <see cref="MigrationInventoryScanRequest.ArtifactSet"/> of
    /// <c>all</c> is rejected; use the overload that returns <see cref="MigrationScanArtifactSet"/>.
    /// </param>
    /// <param name="exportJson">When true, requests the server's JSON attachment form with <c>export=json</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The migration source inventory artifact returned by the server.</returns>
    public async Task<MigrationSourceInventoryArtifact> ScanMigrationSourceAsync(
        MigrationInventoryScanRequest request,
        bool exportJson = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.Equals(request.ArtifactSet, "all", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "artifactSet 'all' returns inventory, manifest, and parity evidence. Use the ScanMigrationSourceAsync overload that returns MigrationScanArtifactSet.",
                nameof(request));
        }

        var query = exportJson ? BuildQuery(("export", "json")) : string.Empty;
        var data = await PostRawAsync(
            $"{ApiPrefix}/import/scan{query}",
            request,
            HonuaAdminJsonContext.Default.MigrationInventoryScanRequest,
            HonuaAdminJsonContext.Default.MigrationSourceInventoryArtifact,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration inventory artifact.", "ScanMigrationSource");
    }

    /// <summary>
    /// Scans a supported source with <c>artifactSet=all</c> and returns the inventory, manifest, and parity evidence.
    /// </summary>
    /// <param name="request">
    /// The migration inventory scan request. <see cref="MigrationInventoryScanRequest.TargetServiceName"/> is forwarded
    /// when set. <see cref="MigrationInventoryScanRequest.ArtifactSet"/> must be <c>all</c> or unset.
    /// </param>
    /// <param name="artifactSet">Must be <c>all</c>. The server then returns <c>{inventory, manifest, parityEvidence}</c>.</param>
    /// <param name="exportJson">When true, requests the server's JSON attachment form with <c>export=json</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The scan artifact envelope returned by the server.</returns>
    public async Task<MigrationScanArtifactSet> ScanMigrationSourceAsync(
        MigrationInventoryScanRequest request,
        string artifactSet,
        bool exportJson = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactSet);
        if (!string.Equals(artifactSet, "all", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only artifactSet 'all' returns the migration scan manifest envelope.", nameof(artifactSet));
        }

        if (request.ArtifactSet is not null &&
            !string.Equals(request.ArtifactSet, "all", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Request artifactSet must be 'all' or unset when requesting the scan manifest envelope.",
                nameof(request));
        }

        var scanRequest = request with { ArtifactSet = "all" };
        var query = exportJson ? BuildQuery(("export", "json")) : string.Empty;
        var data = await PostRawAsync(
            $"{ApiPrefix}/import/scan{query}",
            scanRequest,
            HonuaAdminJsonContext.Default.MigrationInventoryScanRequest,
            HonuaAdminJsonContext.Default.MigrationScanArtifactSet,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration scan artifact set.", "ScanMigrationSource");
    }

    // ── Deploy Control ──────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<DeployPreflightResult> GetDeployPreflightAsync(CancellationToken cancellationToken = default)
        => await GetDeployPreflightAsync(includeDiagnostics: false, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<DeployPreflightResult> GetDeployPreflightAsync(bool includeDiagnostics, CancellationToken cancellationToken = default)
    {
        var query = includeDiagnostics ? BuildQuery(("includeDiagnostics", "true")) : string.Empty;
        var data = await GetRawAsync<DeployPreflightResult>(
            $"{ApiPrefix}/deploy/preflight{query}",
            HonuaAdminJsonContext.Default.DeployPreflightResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null preflight result.", "GetDeployPreflight");
    }

    /// <inheritdoc />
    public async Task<DeployPlan> CreateDeployPlanAsync(CreateDeployPlanRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync(
            $"{ApiPrefix}/deploy/plan",
            request,
            HonuaAdminJsonContext.Default.CreateDeployPlanRequest,
            HonuaAdminJsonContext.Default.DeployPlan,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy plan.", "CreateDeployPlan");
    }

    /// <inheritdoc />
    public async Task<DeployOperation> CreateDeployOperationAsync(CreateDeployOperationRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync(
            $"{ApiPrefix}/deploy/operations",
            request,
            HonuaAdminJsonContext.Default.CreateDeployOperationRequest,
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "CreateDeployOperation");
    }

    /// <inheritdoc />
    public async Task<DeployOperation> GetDeployOperationAsync(string operationId, CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync<DeployOperation>(
            $"{ApiPrefix}/deploy/operations/{HonuaPathSegment.Escape(operationId, nameof(operationId))}",
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "GetDeployOperation");
    }

    /// <inheritdoc />
    public async Task<DeployOperation> SubmitDeployOperationAsync(string operationId, CancellationToken cancellationToken = default)
        => await SubmitDeployOperationAsync(operationId, new SubmitDeployOperationRequest(), cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<DeployOperation> SubmitDeployOperationAsync(string operationId, SubmitDeployOperationRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync<DeployOperation>(
            $"{ApiPrefix}/deploy/operations/{HonuaPathSegment.Escape(operationId, nameof(operationId))}/submit",
            request,
            HonuaAdminJsonContext.Default.SubmitDeployOperationRequest,
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "SubmitDeployOperation");
    }

    /// <inheritdoc />
    public async Task<DeployOperation> RollbackDeployOperationAsync(string operationId, CancellationToken cancellationToken = default)
        => await RollbackDeployOperationAsync(operationId, new RollbackDeployOperationRequest(), cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<DeployOperation> RollbackDeployOperationAsync(string operationId, RollbackDeployOperationRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync<DeployOperation>(
            $"{ApiPrefix}/deploy/operations/{HonuaPathSegment.Escape(operationId, nameof(operationId))}/rollback",
            request,
            HonuaAdminJsonContext.Default.RollbackDeployOperationRequest,
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "RollbackDeployOperation");
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private async Task<T?> GetAsync<T>(
        string url,
        JsonTypeInfo<ApiResponse<T>> typeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = JsonSerializer.Deserialize(body, typeInfo);
        return envelope is not null ? envelope.Data : default;
    }

    private async Task<T?> GetRawAsync<T>(string url, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, CreateRequestUri(url));
        return await SendRawJsonAsync(request, typeInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<T?> PostAsync<T>(
        string url,
        JsonTypeInfo<ApiResponse<T>> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(CreateRequestUri(url), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = JsonSerializer.Deserialize(body, responseTypeInfo);
        return envelope is not null ? envelope.Data : default;
    }

    private async Task<TResponse?> PostAsync<TResponse>(
        string url,
        object requestBody,
        JsonTypeInfo requestTypeInfo,
        JsonTypeInfo<ApiResponse<TResponse>> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(requestBody, requestTypeInfo);
        using var response = await _http.PostAsync(CreateRequestUri(url), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = JsonSerializer.Deserialize(body, responseTypeInfo);
        return envelope is not null ? envelope.Data : default;
    }

    private async Task<TResponse?> PostRawAsync<TResponse>(
        string url,
        object requestBody,
        JsonTypeInfo requestTypeInfo,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(url))
        {
            Content = JsonContent.Create(requestBody, requestTypeInfo)
        };
        return await SendRawJsonAsync(request, responseTypeInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<TResponse?> PostRawAsync<TResponse>(
        string url,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(url))
        {
            Content = new StringContent(string.Empty, Encoding.UTF8, "application/json")
        };
        return await SendRawJsonAsync(request, responseTypeInfo, cancellationToken).ConfigureAwait(false);
    }

    private async Task<TResponse?> SendRawJsonAsync<TResponse>(
        HttpRequestMessage request,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);

        return JsonSerializer.Deserialize(body, responseTypeInfo);
    }

    private async Task<MigrationRunArtifactDownload> GetRawTextAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);

        return new MigrationRunArtifactDownload { Body = body, ETag = GetETag(response) };
    }

    private async Task<TResponse?> PutAsync<TResponse>(
        string url,
        object requestBody,
        JsonTypeInfo requestTypeInfo,
        JsonTypeInfo<ApiResponse<TResponse>> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(requestBody, requestTypeInfo);
        using var response = await _http.PutAsync(CreateRequestUri(url), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = JsonSerializer.Deserialize(body, responseTypeInfo);
        return envelope is not null ? envelope.Data : default;
    }

    private async Task DeleteEnvelopeAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _http.DeleteAsync(
            CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);
    }

    private async Task<(string Body, string? ETag)> SendWithETagAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);
        return (body, GetETag(response));
    }

    private Uri CreateRequestUri(string url)
    {
        var uri = new Uri(url, UriKind.RelativeOrAbsolute);
        if (uri.IsAbsoluteUri || _http.BaseAddress is null) return uri;
        return new Uri(_http.BaseAddress.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/" + url.TrimStart('/'), UriKind.Absolute);
    }

    private static string? GetETag(HttpResponseMessage response) => response.Headers.ETag?.ToString();

    private static string BuildQuery(params ReadOnlySpan<(string Key, string? Value)> parameters)
        => AdminQueryString.Format(parameters);

    private static string NormalizeSecureConnectionId(string id, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Connection ID is required.", parameterName);
        }

        if (!Guid.TryParse(id, out var parsed))
        {
            throw new ArgumentException("Connection ID must be a valid GUID.", parameterName);
        }

        return parsed.ToString("D");
    }
}
