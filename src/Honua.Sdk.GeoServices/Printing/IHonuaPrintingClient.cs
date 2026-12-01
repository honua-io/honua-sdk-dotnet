// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.Printing;

/// <summary>Typed client interface for Honua PrintingTools GPServer endpoints.</summary>
public interface IHonuaPrintingClient
{
    /// <summary>Retrieves PrintingTools export task metadata, including edition-gated format and template choices.</summary>
    Task<PrintServiceInfo> GetServiceInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists available layout templates from <c>Get Layout Templates Info Task/execute</c>.</summary>
    Task<IReadOnlyList<PrintLayoutTemplateInfo>> ListTemplatesAsync(CancellationToken cancellationToken = default);

    /// <summary>Executes a synchronous map export with <c>f=json</c> and returns the output file URL and messages.</summary>
    Task<PrintExportResult> ExportMapAsync(
        PrintMapRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Executes a synchronous map export and returns the bounded binary artifact; dispose the result when done.</summary>
    Task<PrintOutputFile> ExportMapFileAsync(
        PrintMapRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Queues an asynchronous print job via <c>POST .../submitJob</c> and returns the submission receipt.</summary>
    Task<PrintJobSubmission> SubmitJobAsync(
        PrintMapRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches the current status snapshot for an asynchronous print job via <c>GET .../jobs/{jobId}</c>.</summary>
    Task<PrintJobStatus> GetJobStatusAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches the <c>Output_File</c> download descriptor for a completed print job.</summary>
    Task<PrintOutputParameter> GetJobResultAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>Polls <see cref="GetJobStatusAsync"/> until the print job reaches a terminal state or times out.</summary>
    Task<PrintJobStatus> WaitForJobAsync(
        string jobId,
        PrintJobPollOptions? pollOptions = null,
        CancellationToken cancellationToken = default);

    /// <summary>Downloads a bounded print artifact from a result URL; dispose the returned file when done.</summary>
    Task<PrintOutputFile> DownloadOutputFileAsync(
        Uri outputUrl,
        long? maxResponseBytes = null,
        CancellationToken cancellationToken = default);
}
