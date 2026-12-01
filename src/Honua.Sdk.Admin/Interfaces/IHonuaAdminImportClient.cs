// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Multi-format dataset import and import-job operations over <c>/api/v1/admin/import</c>.</summary>
public interface IHonuaAdminImportClient
{
    /// <summary>Gets the geospatial file formats supported for dataset import.</summary>
    Task<DatasetImportFormatsResponse> GetSupportedImportFormatsAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets the current server import configuration limits.</summary>
    Task<DatasetImportLimits> GetImportLimitsAsync(CancellationToken cancellationToken = default);

    /// <summary>Imports a geospatial dataset from a stream, local file, or public URL, optionally polling background jobs.</summary>
    Task<DatasetImportOutcome> ImportDatasetAsync(DatasetImportRequest request, CancellationToken cancellationToken = default);

    /// <summary>Lists active dataset import jobs visible to the caller.</summary>
    Task<IReadOnlyList<DatasetImportJobProgress>> ListImportJobsAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets the current progress of a background dataset import job.</summary>
    Task<DatasetImportJobProgress> GetImportJobStatusAsync(string jobId, CancellationToken cancellationToken = default);

    /// <summary>Polls a dataset import job until it reaches a terminal status or the timeout elapses.</summary>
    Task<DatasetImportJobProgress> WaitForImportJobAsync(
        string jobId,
        DatasetJobPollOptions? pollOptions = null,
        CancellationToken cancellationToken = default);

    /// <summary>Requests cancellation of a running dataset import job.</summary>
    Task<DatasetImportCancelResponse> CancelImportJobAsync(string jobId, CancellationToken cancellationToken = default);
}
