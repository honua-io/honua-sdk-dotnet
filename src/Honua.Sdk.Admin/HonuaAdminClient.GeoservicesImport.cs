// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Discovers the layers and metadata exposed by a GeoServices REST service.</summary>
    public async Task<GeoservicesDiscoverResponse> DiscoverGeoservicesServiceAsync(
        GeoservicesDiscoverRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var post = CreateReadingPost(
            $"{ApiPrefix}/import/geoservices/discover",
            JsonContent.Create(request, HonuaAdminJsonContext.Default.GeoservicesDiscoverRequest));
        var data = await SendRawJsonAsync(post, HonuaAdminJsonContext.Default.GeoservicesDiscoverResponse, cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null discovery response.", "DiscoverGeoservicesService");
    }

    /// <summary>Queues a single-layer GeoServices import job on the server.</summary>
    public async Task<GeoservicesImportJobResponse> StartGeoservicesImportAsync(
        GeoservicesStartImportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var data = await PostRawAsync(
            $"{ApiPrefix}/import/geoservices/start",
            request,
            HonuaAdminJsonContext.Default.GeoservicesStartImportRequest,
            HonuaAdminJsonContext.Default.GeoservicesImportJobResponse,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null import job response.", "StartGeoservicesImport");
    }

    /// <summary>Lists active GeoServices import jobs.</summary>
    public async Task<IReadOnlyList<GeoservicesImportProgress>> ListGeoservicesImportJobsAsync(
        CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync(
            $"{ApiPrefix}/import/geoservices/jobs",
            HonuaAdminJsonContext.Default.GeoservicesImportJobsResponse,
            cancellationToken).ConfigureAwait(false);

        return data?.Jobs ?? throw new HonuaAdminOperationException("Server returned no data.", "ListGeoservicesImportJobs");
    }

    /// <summary>Gets the current status of a GeoServices import job.</summary>
    public async Task<GeoservicesImportProgress> GetGeoservicesImportJobStatusAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        var data = await GetRawAsync(
            $"{ApiPrefix}/import/geoservices/jobs/{HonuaPathSegment.Escape(jobId, nameof(jobId))}",
            HonuaAdminJsonContext.Default.GeoservicesImportProgress,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null import job status.", "GetGeoservicesImportJobStatus");
    }

    /// <summary>Requests cancellation of a running GeoServices import job.</summary>
    public async Task<GeoservicesImportCancelResponse> CancelGeoservicesImportJobAsync(
        string jobId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        var data = await PostRawAsync(
            $"{ApiPrefix}/import/geoservices/jobs/{HonuaPathSegment.Escape(jobId, nameof(jobId))}/cancel",
            HonuaAdminJsonContext.Default.GeoservicesImportCancelResponse,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null cancel response.", "CancelGeoservicesImportJob");
    }

    /// <summary>Polls a GeoServices import job until it reaches a terminal status or times out.</summary>
    public async Task<GeoservicesImportProgress> WaitForGeoservicesImportJobAsync(
        string jobId,
        TimeSpan? pollInterval = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        var interval = pollInterval ?? TimeSpan.FromSeconds(2);
        var bound = timeout ?? TimeSpan.FromMinutes(30);
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(pollInterval), interval, "Poll interval must be greater than zero.");
        }

        var maxTimerTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
        if (bound <= TimeSpan.Zero || bound > maxTimerTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), bound, $"Timeout must be greater than zero and at most {maxTimerTimeout}.");
        }

        using var timeoutCts = new CancellationTokenSource(bound);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            return await PollGeoservicesImportJobAsync(jobId, interval, linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw HonuaAdminOperationException.WaitExpired($"GeoServices import job '{jobId}' did not reach a terminal status within {bound}.", ex);
        }
    }

    private async Task<GeoservicesImportProgress> PollGeoservicesImportJobAsync(
        string jobId,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var progress = await GetGeoservicesImportJobStatusAsync(jobId, cancellationToken).ConfigureAwait(false);
            if (IsTerminalGeoservicesImportStatus(progress.Status))
            {
                return progress;
            }

            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool IsTerminalGeoservicesImportStatus(GeoservicesImportStatus status) => status is
        GeoservicesImportStatus.Completed or
        GeoservicesImportStatus.NeedsReview or
        GeoservicesImportStatus.Failed or
        GeoservicesImportStatus.Cancelled;
}
