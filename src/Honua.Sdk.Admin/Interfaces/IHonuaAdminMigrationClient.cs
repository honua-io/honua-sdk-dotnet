// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Migration source scanning, GeoServices import, and batch migration lifecycle operations.</summary>
public interface IHonuaAdminMigrationClient
{
    /// <summary>Scans a supported source environment and returns the migration source inventory artifact.</summary>
    Task<MigrationSourceInventoryArtifact> ScanMigrationSourceAsync(
        MigrationInventoryScanRequest request,
        bool exportJson = false,
        CancellationToken cancellationToken = default);

    /// <summary>Scans a supported source with <c>artifactSet=all</c> and returns the inventory, manifest, and parity evidence.</summary>
    Task<MigrationScanArtifactSet> ScanMigrationSourceAsync(
        MigrationInventoryScanRequest request,
        string artifactSet,
        bool exportJson = false,
        CancellationToken cancellationToken = default);

    /// <summary>Discovers the layers and metadata exposed by a GeoServices REST service.</summary>
    Task<GeoservicesDiscoverResponse> DiscoverGeoservicesServiceAsync(
        GeoservicesDiscoverRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Queues a single-layer GeoServices import job on the server.</summary>
    Task<GeoservicesImportJobResponse> StartGeoservicesImportAsync(
        GeoservicesStartImportRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Lists active GeoServices import jobs.</summary>
    Task<IReadOnlyList<GeoservicesImportProgress>> ListGeoservicesImportJobsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>Gets the current status of a GeoServices import job.</summary>
    Task<GeoservicesImportProgress> GetGeoservicesImportJobStatusAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>Requests cancellation of a running GeoServices import job.</summary>
    Task<GeoservicesImportCancelResponse> CancelGeoservicesImportJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>Polls a GeoServices import job until it reaches a terminal status or times out.</summary>
    Task<GeoservicesImportProgress> WaitForGeoservicesImportJobAsync(
        string jobId,
        TimeSpan? pollInterval = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);

    /// <summary>Starts an ordered, resumable multi-layer batch migration run.</summary>
    Task<MigrationBatchResponse> StartMigrationBatchAsync(
        MigrationBatchStartRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Gets the rolled-up status and per-child progress of a batch migration run.</summary>
    Task<MigrationBatchResponse> GetMigrationBatchAsync(
        string batchId,
        CancellationToken cancellationToken = default);

    /// <summary>Lists migration runs, most recent first.</summary>
    Task<MigrationRunListResponse> ListMigrationRunsAsync(
        MigrationRunListQuery? query = null,
        CancellationToken cancellationToken = default);

    /// <summary>Gets a single migration run by identifier.</summary>
    Task<MigrationRunDto> GetMigrationRunAsync(
        string runId,
        CancellationToken cancellationToken = default);

    /// <summary>Marks a running migration run as cancelled.</summary>
    Task<MigrationRunDto> CancelMigrationRunAsync(
        string runId,
        string? reason = null,
        CancellationToken cancellationToken = default);

    /// <summary>Downloads the raw JSON evidence pack recorded for a migration run.</summary>
    Task<MigrationRunArtifactDownload> GetMigrationRunEvidencePackAsync(
        string runId,
        CancellationToken cancellationToken = default);

    /// <summary>Downloads and parses the signed reconciliation scorecard recorded for a migration run.</summary>
    Task<MigrationReconciliationScorecard> GetMigrationRunReconciliationScorecardAsync(
        string runId,
        CancellationToken cancellationToken = default);
}
