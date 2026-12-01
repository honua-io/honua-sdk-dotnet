// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Internal;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient : IHonuaAdminExportClient
{
    /// <summary>Exports a published layer as a bounded stream, polling and downloading automatically when queued asynchronously.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "HTTP response lifetime is transferred to the ResponseOwningStream owned by the returned LayerExportResult.")]
    public async Task<LayerExportResult> ExportLayerAsync(
        LayerExportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateExportRequest(request);

        var url = BuildExportUrl(request);
        var response = await _http.GetAsync(
            CreateRequestUri(url),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Accepted)
        {
            return await HandleAcceptedExportAsync(response, request, cancellationToken).ConfigureAwait(false);
        }

        return await CreateStreamingExportResultAsync(
            response,
            new ExportStreamContext(request.MaxDownloadBytes),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets the current status of an asynchronous layer export operation.</summary>
    public Task<LayerExportJobProgress> GetExportJobStatusAsync(
        string operationId,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(operationId, nameof(operationId));
        return GetExportJobStatusByUrlAsync($"{ApiPrefix}/operations/{escaped}", cancellationToken);
    }

    /// <summary>Polls an asynchronous layer export operation until it reaches a terminal status or the timeout elapses.</summary>
    public Task<LayerExportJobProgress> WaitForExportJobAsync(
        string operationId,
        DatasetJobPollOptions? pollOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        var spec = new DatasetJobPollSpec<LayerExportJobProgress>(
            ct => GetExportJobStatusAsync(operationId, ct),
            IsTerminalExportStatus,
            $"Layer export operation '{operationId}'");
        return DatasetJobPoller.PollUntilTerminalAsync(spec, pollOptions, cancellationToken);
    }

    /// <summary>Requests cancellation of a queued or running layer export operation.</summary>
    public async Task<LayerExportCancelResponse> CancelExportJobAsync(
        string operationId,
        CancellationToken cancellationToken = default)
    {
        var escaped = HonuaPathSegment.Escape(operationId, nameof(operationId));
        return await PostRawAsync(
                $"{ApiPrefix}/operations/{escaped}/cancel",
                HonuaAdminJsonContext.Default.LayerExportCancelResponse,
                cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned null export cancel response.", "CancelExportJob");
    }

    /// <summary>Downloads a completed export artifact as a bounded stream the caller disposes.</summary>
    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "HTTP response lifetime is transferred to the ResponseOwningStream owned by the returned LayerExportResult.")]
    public async Task<LayerExportResult> DownloadExportArtifactAsync(
        Uri downloadUrl,
        long? maxDownloadBytes = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(downloadUrl);
        var cap = maxDownloadBytes ?? LayerExportRequest.DefaultMaxDownloadBytes;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(cap, 0L, nameof(maxDownloadBytes));
        ValidateDownloadUri(downloadUrl);

        var response = await _http.GetAsync(
            downloadUrl.IsAbsoluteUri ? downloadUrl : CreateRequestUri(downloadUrl.OriginalString),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        return await CreateStreamingExportResultAsync(
            response,
            new ExportStreamContext(cap),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<LayerExportResult> HandleAcceptedExportAsync(
        HttpResponseMessage response,
        LayerExportRequest request,
        CancellationToken cancellationToken)
    {
        LayerExportAcceptedJob accepted;
        using (response)
        {
            var body = await BoundedReadStream.ReadBoundedErrorBodyAsync(response.Content, cancellationToken).ConfigureAwait(false);
            accepted = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.LayerExportAcceptedJob)
                ?? throw new HonuaAdminOperationException("Server returned null export acceptance payload.", "ExportLayer");
        }

        if (!request.WaitForCompletion)
        {
            return new LayerExportResult { IsQueued = true, AcceptedJob = accepted };
        }

        var statusUrl = ResolveExportStatusUrl(accepted);
        var spec = new DatasetJobPollSpec<LayerExportJobProgress>(
            ct => GetExportJobStatusByUrlAsync(statusUrl, ct),
            IsTerminalExportStatus,
            $"Layer export operation '{accepted.OperationId}'");
        var progress = await DatasetJobPoller.PollUntilTerminalAsync(spec, request.PollOptions, cancellationToken).ConfigureAwait(false);
        return await DownloadCompletedExportAsync(accepted, progress, request.MaxDownloadBytes, cancellationToken).ConfigureAwait(false);
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "HTTP response lifetime is transferred to the ResponseOwningStream owned by the returned LayerExportResult.")]
    private async Task<LayerExportResult> DownloadCompletedExportAsync(
        LayerExportAcceptedJob accepted,
        LayerExportJobProgress progress,
        long maxDownloadBytes,
        CancellationToken cancellationToken)
    {
        if (progress.Status == LayerExportJobStatus.Failed)
        {
            throw new HonuaAdminOperationException(
                progress.ErrorMessage ?? $"Export operation '{progress.JobId}' failed.",
                "ExportLayer");
        }

        if (progress.Status == LayerExportJobStatus.Cancelled)
        {
            throw new HonuaAdminOperationException(
                $"Export operation '{progress.JobId}' was cancelled.",
                "ExportLayer");
        }

        if (string.IsNullOrWhiteSpace(progress.DownloadUrl) ||
            !Uri.TryCreate(progress.DownloadUrl, UriKind.RelativeOrAbsolute, out var downloadUri))
        {
            throw new HonuaAdminOperationException(
                $"Completed export operation '{progress.JobId}' did not provide a valid download URL.",
                "ExportLayer");
        }

        ValidateDownloadUri(downloadUri);
        var targetUri = downloadUri.IsAbsoluteUri ? downloadUri : CreateRequestUri(downloadUri.OriginalString);
        var response = await _http.GetAsync(
            targetUri,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        return await CreateStreamingExportResultAsync(
            response,
            new ExportStreamContext(maxDownloadBytes, accepted, progress),
            cancellationToken).ConfigureAwait(false);
    }

    private readonly record struct ExportStreamContext(
        long MaxDownloadBytes,
        LayerExportAcceptedJob? AcceptedJob = null,
        LayerExportJobProgress? JobProgress = null);

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "HTTP response lifetime is transferred to the ResponseOwningStream owned by the returned LayerExportResult.")]
    private static async Task<LayerExportResult> CreateStreamingExportResultAsync(
        HttpResponseMessage response,
        ExportStreamContext context,
        CancellationToken cancellationToken)
    {
        var declaredLength = await EnsureDownloadResponseValidAsync(response, context.MaxDownloadBytes, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            var rawStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var boundedStream = new BoundedReadStream(new ResponseOwningStream(rawStream, response), context.MaxDownloadBytes, "ExportLayer");
            return new LayerExportResult(boundedStream)
            {
                ContentType = response.Content.Headers.ContentType?.MediaType,
                FileName = ExtractDownloadFileName(response),
                ContentLength = declaredLength,
                IsQueued = false,
                AcceptedJob = context.AcceptedJob,
                JobProgress = context.JobProgress,
            };
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task<long?> EnsureDownloadResponseValidAsync(
        HttpResponseMessage response,
        long maxDownloadBytes,
        CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            using (response)
            {
                var errorBody = await BoundedReadStream.ReadBoundedErrorBodyAsync(response.Content, cancellationToken).ConfigureAwait(false);
                await AdminHttpHelper.EnsureSuccessAsync(response, errorBody, "Layer export failed").ConfigureAwait(false);
            }
        }

        var declaredLength = response.Content.Headers.ContentLength;
        if (declaredLength is { } length && length > maxDownloadBytes)
        {
            response.Dispose();
            throw new HonuaAdminOperationException(
                $"Export download size ({length} bytes) exceeds maximum allowed size of {maxDownloadBytes} bytes.",
                "ExportLayer");
        }

        return declaredLength;
    }

    private async Task<LayerExportJobProgress> GetExportJobStatusByUrlAsync(
        string statusUrl,
        CancellationToken cancellationToken)
        => await GetRawAsync(
                statusUrl,
                HonuaAdminJsonContext.Default.LayerExportJobProgress,
                cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned null export job progress.", "GetExportJobStatus");

    private string ResolveExportStatusUrl(LayerExportAcceptedJob accepted)
    {
        if (string.IsNullOrWhiteSpace(accepted.StatusUrl))
        {
            return $"{ApiPrefix}/operations/{HonuaPathSegment.Escape(accepted.OperationId, nameof(accepted.OperationId))}";
        }

        if (!NextLinkOriginValidator.IsSameOrigin(accepted.StatusUrl, _http.BaseAddress))
        {
            throw new HonuaAdminOperationException(
                NextLinkOriginValidator.CrossOriginMessage(accepted.StatusUrl),
                "ExportLayer");
        }

        return accepted.StatusUrl;
    }

    private static string BuildExportUrl(LayerExportRequest request)
    {
        var escapedService = HonuaPathSegment.Escape(request.ServiceName, nameof(request.ServiceName));
        var layerSegment = request.LayerId.ToString(CultureInfo.InvariantCulture);
        var outFields = request.OutFields is { Count: > 0 } fields
            ? string.Join(",", fields)
            : null;
        var outSr = request.OutputSrid?.ToString(CultureInfo.InvariantCulture);
        var bbox = request.BoundingBox?.ToQueryValue();

        var query = BuildQuery(
            ("format", request.Format),
            ("where", request.Where),
            ("bbox", bbox),
            ("outFields", outFields),
            ("outSR", outSr));
        return $"{ApiPrefix}/services/{escapedService}/layers/{layerSegment}/export{query}";
    }

    private static string? ExtractDownloadFileName(HttpResponseMessage response)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        var raw = disposition?.FileNameStar ?? disposition?.FileName;
        return string.IsNullOrWhiteSpace(raw) ? null : raw.Trim('"');
    }

    private static void ValidateExportRequest(LayerExportRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ServiceName, nameof(request.ServiceName));
        ArgumentOutOfRangeException.ThrowIfNegative(request.LayerId, nameof(request.LayerId));
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Format, nameof(request.Format));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.MaxDownloadBytes, 0L, nameof(request.MaxDownloadBytes));
        request.PollOptions?.Validate();
    }

    private static void ValidateDownloadUri(Uri downloadUri)
    {
        if (!downloadUri.IsAbsoluteUri)
        {
            if (downloadUri.OriginalString.StartsWith("//", StringComparison.Ordinal))
            {
                throw new HonuaAdminOperationException(
                    "Export download URL must not be a protocol-relative URI.",
                    "ExportLayer");
            }

            return;
        }

        if (downloadUri.Scheme != Uri.UriSchemeHttp && downloadUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new HonuaAdminOperationException(
                $"Unsupported export download URL scheme '{downloadUri.Scheme}'.",
                "ExportLayer");
        }
    }

    private static bool IsTerminalExportStatus(LayerExportJobProgress progress) => progress.Status is
        LayerExportJobStatus.Completed or
        LayerExportJobStatus.Failed or
        LayerExportJobStatus.Cancelled;
}
