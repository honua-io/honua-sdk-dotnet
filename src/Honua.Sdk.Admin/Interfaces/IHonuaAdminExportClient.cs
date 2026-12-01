// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Multi-format layer export and export-job operations over <c>/api/v1/admin/services/.../export</c>.</summary>
public interface IHonuaAdminExportClient
{
    /// <summary>Exports a published layer as a bounded stream, polling and downloading automatically when queued asynchronously.</summary>
    Task<LayerExportResult> ExportLayerAsync(LayerExportRequest request, CancellationToken cancellationToken = default);

    /// <summary>Gets the current status of an asynchronous layer export operation.</summary>
    Task<LayerExportJobProgress> GetExportJobStatusAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Polls an asynchronous layer export operation until it reaches a terminal status or the timeout elapses.</summary>
    Task<LayerExportJobProgress> WaitForExportJobAsync(
        string operationId,
        DatasetJobPollOptions? pollOptions = null,
        CancellationToken cancellationToken = default);

    /// <summary>Requests cancellation of a queued or running layer export operation.</summary>
    Task<LayerExportCancelResponse> CancelExportJobAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>Downloads a completed export artifact as a bounded stream the caller disposes.</summary>
    Task<LayerExportResult> DownloadExportArtifactAsync(
        Uri downloadUrl,
        long? maxDownloadBytes = null,
        CancellationToken cancellationToken = default);
}
