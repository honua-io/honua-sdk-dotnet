// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Internal;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists all published layers for a connection across every service, or for a single named service.</summary>
    public Task<IReadOnlyList<PublishedLayerSummary>> ListLayersAsync(
        string connectionId, string? serviceName = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        if (!string.IsNullOrWhiteSpace(serviceName))
        {
            return ListLayersForServiceAsync(normalizedConnectionId, serviceName, cancellationToken);
        }

        return ListLayersAcrossServicesAsync(normalizedConnectionId, cancellationToken);
    }

    private Task<IReadOnlyList<PublishedLayerSummary>> ListLayersForServiceAsync(
        string normalizedConnectionId, string serviceName, CancellationToken cancellationToken)
        => AdminCatalogWalker.ReadAllAsync(
            (pageNumber, token) => ReadLayerSliceAsync(normalizedConnectionId, serviceName, pageNumber, token),
            cancellationToken);

    private async Task<IReadOnlyList<PublishedLayerSummary>> ListLayersAcrossServicesAsync(
        string normalizedConnectionId, CancellationToken cancellationToken)
    {
        var services = await ListServicesAsync(cancellationToken).ConfigureAwait(false);
        var seenServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var layers = new List<PublishedLayerSummary>();
        foreach (var service in services)
        {
            if (string.IsNullOrWhiteSpace(service.ServiceName) || !seenServices.Add(service.ServiceName))
            {
                continue;
            }

            var serviceLayers = await ListLayersForServiceAsync(
                normalizedConnectionId, service.ServiceName, cancellationToken).ConfigureAwait(false);
            layers.AddRange(serviceLayers);
        }

        return layers;
    }

    /// <summary>Returns one page of layers published on a connection.</summary>
    public async Task<PublishedLayerPage> ListLayersPageAsync(
        string connectionId, LayerListQuery? query = null, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var data = await GetAsync<PublishedLayerPage>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers/{AdminCatalogQuery.ForLayers(query)}",
            HonuaAdminJsonContext.Default.ApiResponsePublishedLayerPage,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListLayersPage");
    }

    private async Task<AdminCatalogWalker.Slice<PublishedLayerSummary>> ReadLayerSliceAsync(
        string connectionId, string? serviceName, int pageNumber, CancellationToken cancellationToken)
    {
        var page = await ListLayersPageAsync(
            connectionId,
            new LayerListQuery { Page = pageNumber, ServiceName = serviceName },
            cancellationToken).ConfigureAwait(false);
        return new AdminCatalogWalker.Slice<PublishedLayerSummary>(page.Items, page.Page, page.Total);
    }

    /// <summary>Publishes a PostGIS table as a layer on a connection, waiting for the background job when the server queues a large table.</summary>
    public async Task<PublishedLayerSummary> PublishLayerAsync(string connectionId, PublishLayerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.PollOptions?.Validate();
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        using var content = JsonContent.Create(request, HonuaAdminJsonContext.Default.PublishLayerRequest);
        using var response = await _http.PostOrFailAsync(
            CreateRequestUri($"{LayersPath(normalizedConnectionId)}/"), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            var accepted = AdminHttpHelper.WriteJson.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponseLayerPublishAcceptedJob, "Admin API response")?.Data
                ?? throw HonuaAdminOperationException.ForWrite("Server queued the publish without a job.", PublishLayerOperation);
            return await CompleteQueuedPublishAsync(new QueuedLayerPublish(normalizedConnectionId, request, accepted), cancellationToken)
                .ConfigureAwait(false);
        }

        return RequirePublishedLayer(AdminHttpHelper.WriteJson.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponsePublishedLayerSummary, "Admin API response")?.Data);
    }

    /// <summary>Gets the progress and outcome of a background layer publish job.</summary>
    public async Task<LayerPublishJobStatus> GetLayerPublishJobAsync(string connectionId, string jobId, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        return await GetLayerPublishJobByUrlAsync(
            $"{LayersPath(normalizedConnectionId)}/jobs/{HonuaPathSegment.Escape(jobId, nameof(jobId))}",
            cancellationToken).ConfigureAwait(false);
    }

    private const string PublishLayerOperation = "PublishLayer";

    private sealed record QueuedLayerPublish(string ConnectionId, PublishLayerRequest Request, LayerPublishAcceptedJob Job);

    private static string LayersPath(string normalizedConnectionId)
        => $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/layers";

    private async Task<PublishedLayerSummary> CompleteQueuedPublishAsync(QueuedLayerPublish queued, CancellationToken cancellationToken)
    {
        var statusUrl = ResolveLayerPublishStatusUrl(queued);
        var spec = new DatasetJobPollSpec<LayerPublishJobStatus>(
            token => GetLayerPublishJobByUrlAsync(statusUrl, token),
            job => job.IsTerminal,
            $"Layer publish job '{queued.Job.JobId}'");
        var job = await DatasetJobPoller.PollUntilTerminalAsync(spec, queued.Request.PollOptions, cancellationToken).ConfigureAwait(false);
        if (job.Status != LayerPublishJobState.Completed)
        {
            var message = job.ErrorMessage ?? $"Layer publish job '{job.JobId}' ended {job.Status}; nothing was published.";
            throw job.Status == LayerPublishJobState.Failed
                ? HonuaAdminOperationException.Failed(message, PublishLayerOperation)
                : HonuaAdminOperationException.Cancelled(message, PublishLayerOperation);
        }

        var storageLayerId = job.StorageLayerId
            ?? throw new HonuaAdminOperationException(
                $"Layer publish job '{job.JobId}' completed without a storage layer id.", PublishLayerOperation);
        var layers = await ListLayersAsync(
            queued.ConnectionId,
            string.IsNullOrWhiteSpace(queued.Request.ServiceName) ? "default" : queued.Request.ServiceName,
            cancellationToken).ConfigureAwait(false);
        return layers.FirstOrDefault(layer => layer.StorageLayerId == storageLayerId)
            ?? throw new HonuaAdminOperationException(
                $"Layer publish job '{job.JobId}' completed, but storage layer {storageLayerId} is not listed on the connection.",
                PublishLayerOperation);
    }

    private string ResolveLayerPublishStatusUrl(QueuedLayerPublish queued)
    {
        var statusUrl = queued.Job.StatusUrl;
        if (string.IsNullOrWhiteSpace(statusUrl))
        {
            return $"{LayersPath(queued.ConnectionId)}/jobs/{HonuaPathSegment.Escape(queued.Job.JobId, nameof(queued.Job.JobId))}";
        }

        return NextLinkOriginValidator.IsSameOrigin(statusUrl, _http.BaseAddress)
            ? statusUrl
            : throw new HonuaAdminOperationException(NextLinkOriginValidator.CrossOriginMessage(statusUrl), PublishLayerOperation);
    }

    private async Task<LayerPublishJobStatus> GetLayerPublishJobByUrlAsync(string statusUrl, CancellationToken cancellationToken)
        => await GetAsync(statusUrl, HonuaAdminJsonContext.Default.ApiResponseLayerPublishJobStatus, cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no layer publish job status.", "GetLayerPublishJob");

    private static PublishedLayerSummary RequirePublishedLayer(PublishedLayerSummary? summary)
        => summary is null || (summary.LayerId == 0 && string.IsNullOrWhiteSpace(summary.LayerName))
            ? throw HonuaAdminOperationException.ForWrite("Server reported success without a published layer.", PublishLayerOperation)
            : summary;

    /// <summary>Discovers PostGIS tables available on a connection.</summary>
    public async Task<TableDiscoveryResponse> DiscoverTablesAsync(string connectionId, CancellationToken cancellationToken = default)
    {
        var normalizedConnectionId = NormalizeSecureConnectionId(connectionId, nameof(connectionId));
        var url = $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(normalizedConnectionId, nameof(normalizedConnectionId))}/tables";
        using var response = await _http.GetOrFailAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");

        var result = AdminHttpHelper.Json.ReadOrDefault(body, HonuaAdminJsonContext.Default.TableDiscoveryResponse, "Admin API response");
        return result ?? throw new HonuaAdminOperationException("Server returned null discovery response.", "DiscoverTables");
    }
}
