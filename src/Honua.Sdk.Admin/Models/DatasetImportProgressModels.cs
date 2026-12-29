// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Lifecycle status of a background dataset import job.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<DatasetImportStatus>))]
public enum DatasetImportStatus
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown = -1,

    /// <summary>Job is queued waiting for a worker.</summary>
    Queued = 0,

    /// <summary>Job is actively importing features.</summary>
    Processing = 1,

    /// <summary>Job completed successfully.</summary>
    Completed = 2,

    /// <summary>Job failed with an error.</summary>
    Failed = 3,

    /// <summary>Job was cancelled before completion.</summary>
    Cancelled = 4,
}

/// <summary>Inferred attribute column created during dataset import.</summary>
public sealed record DatasetImportTypedColumn
{
    /// <summary>Column name.</summary>
    public required string Name { get; init; }

    /// <summary>PostgreSQL column type name.</summary>
    public required string PostgresType { get; init; }
}

/// <summary>Validation diagnostic reported during dataset import.</summary>
public sealed record DatasetImportValidationIssue
{
    /// <summary>Machine-readable validation error code.</summary>
    public required string Code { get; init; }

    /// <summary>Human-readable diagnostic message.</summary>
    public required string Message { get; init; }

    /// <summary>Zero-based feature index associated with the issue, when applicable.</summary>
    public int? FeatureIndex { get; init; }

    /// <summary>Field name associated with the issue, when applicable.</summary>
    public string? Field { get; init; }

    /// <summary>Severity of the validation issue.</summary>
    public DatasetImportValidationSeverity Severity { get; init; } = DatasetImportValidationSeverity.Unknown;
}

/// <summary>Synchronous dataset import result returned with HTTP 200; a refused import throws <see cref="Honua.Sdk.Admin.Exceptions.HonuaAdminApiException"/> whose <c>FailureReceipt</c> carries the error code, per-row errors and warnings.</summary>
public sealed record DatasetImportResult
{
    /// <summary>Whether the dataset import succeeded.</summary>
    public bool Success { get; init; }

    /// <summary>Number of features imported.</summary>
    public int FeatureCount { get; init; }

    /// <summary>Logical table name requested by the caller.</summary>
    public required string TableName { get; init; }

    /// <summary>Physical staging table name written in PostgreSQL.</summary>
    public string? PhysicalTableName { get; init; }

    /// <summary>Database schema where the table was created.</summary>
    public string? Schema { get; init; }

    /// <summary>Import source kind (for example <c>file</c>, <c>url</c>, or <c>cloud-file</c>).</summary>
    public string SourceKind { get; init; } = "file";

    /// <summary>Source URL when imported from a remote URL.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The dataset import JSON contract represents source URLs as strings.")]
    public string? SourceUrl { get; init; }

    /// <summary>Server-assigned upload identifier.</summary>
    public string? UploadId { get; init; }

    /// <summary>Shared object-storage identifier when staged remotely.</summary>
    public string? CloudFileId { get; init; }

    /// <summary>Detected dataset file format.</summary>
    public DatasetFileFormat Format { get; init; } = DatasetFileFormat.Unknown;

    /// <summary>Detected source SRID, when identified.</summary>
    public int? DetectedSrid { get; init; }

    /// <summary>Effective source SRID used during import.</summary>
    public int? SourceSrid { get; init; }

    /// <summary>SRID stored in the target table.</summary>
    public int? StoredSrid { get; init; }

    /// <summary>Whether geometries were reprojected during import.</summary>
    public bool Reprojected { get; init; }

    /// <summary>Coordinate epoch stored for the target CRS, when applicable.</summary>
    public double? StorageCrsCoordinateEpoch { get; init; }

    /// <summary>Error message when <see cref="Success"/> is <see langword="false"/>.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Machine-readable error code when <see cref="Success"/> is <see langword="false"/>.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Structured validation diagnostics reported during import.</summary>
    public IReadOnlyList<DatasetImportValidationIssue> ValidationErrors { get; init; } = [];

    /// <summary>Number of invalid geometries automatically repaired during import.</summary>
    public int RepairedGeometryCount { get; init; }

    /// <summary>Total server-side import duration.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Non-fatal warnings produced during import.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Inferred typed attribute columns created on the target table.</summary>
    public IReadOnlyList<DatasetImportTypedColumn> TypedColumns { get; init; } = [];
}

/// <summary>Acknowledgement returned with HTTP 202 when a dataset import is queued as a background job.</summary>
public sealed record DatasetImportAcceptedJob
{
    /// <summary>Identifier of the queued background import job.</summary>
    public required string JobId { get; init; }

    /// <summary>Human-readable acceptance message.</summary>
    public required string Message { get; init; }

    /// <summary>Relative status polling URL for the job.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The background import JSON contract represents status URLs as relative strings.")]
    public required string StatusUrl { get; init; }

    /// <summary>Relative cancellation URL for the job.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The background import JSON contract represents cancel URLs as relative strings.")]
    public required string CancelUrl { get; init; }

    /// <summary>Upload operation identifier, when assigned.</summary>
    public string? UploadId { get; init; }

    /// <summary>Optional lineage operation instance identifier.</summary>
    public string? OperationInstanceId { get; init; }

    /// <summary>Server correlation identifier.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Optional audit identifier.</summary>
    public string? AuditId { get; init; }

    /// <summary>Optional proposal identifier.</summary>
    public string? ProposalId { get; init; }
}

/// <summary>Progress snapshot of a background dataset import job.</summary>
public sealed record DatasetImportJobProgress
{
    /// <summary>Import job identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>Optional lineage operation instance identifier.</summary>
    public string? OperationInstanceId { get; init; }

    /// <summary>Server correlation identifier.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Optional audit identifier.</summary>
    public string? AuditId { get; init; }

    /// <summary>Optional proposal identifier.</summary>
    public string? ProposalId { get; init; }

    /// <summary>Current job lifecycle status.</summary>
    public DatasetImportStatus Status { get; init; } = DatasetImportStatus.Unknown;

    /// <summary>Number of features processed so far.</summary>
    public int FeaturesProcessed { get; init; }

    /// <summary>Estimated total feature count, when known.</summary>
    public int? EstimatedTotalFeatures { get; init; }

    /// <summary>Number of database batches committed.</summary>
    public int BatchesCommitted { get; init; }

    /// <summary>Number of features that failed to import.</summary>
    public int FailedFeatures { get; init; }

    /// <summary>Number of geometries repaired during import.</summary>
    public int RepairedFeatures { get; init; }

    /// <summary>Bytes read from the input dataset so far.</summary>
    public long BytesRead { get; init; }

    /// <summary>Total input dataset size in bytes, when known.</summary>
    public long? TotalBytes { get; init; }

    /// <summary>Completion percentage between 0 and 100, when computable.</summary>
    public double? PercentComplete { get; init; }

    /// <summary>Logical table name being imported.</summary>
    public required string TableName { get; init; }

    /// <summary>Target database schema once completed.</summary>
    public string? Schema { get; init; }

    /// <summary>Physical table name once completed.</summary>
    public string? PhysicalTableName { get; init; }

    /// <summary>Matching registered database connection identifier once completed, when unique.</summary>
    public string? ConnectionId { get; init; }

    /// <summary>Original uploaded file name.</summary>
    public string? FileName { get; init; }

    /// <summary>Import source kind.</summary>
    public string SourceKind { get; init; } = "file";

    /// <summary>Source URL when imported from a remote URL.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The dataset import JSON contract represents source URLs as strings.")]
    public string? SourceUrl { get; init; }

    /// <summary>Shared object-storage identifier when staged remotely.</summary>
    public string? CloudFileId { get; init; }

    /// <summary>Upload operation identifier.</summary>
    public string? UploadId { get; init; }

    /// <summary>Detected source SRID, when identified.</summary>
    public int? DetectedSrid { get; init; }

    /// <summary>Effective source SRID.</summary>
    public int? SourceSrid { get; init; }

    /// <summary>Stored target SRID.</summary>
    public int? StoredSrid { get; init; }

    /// <summary>Whether geometries were reprojected during import.</summary>
    public bool Reprojected { get; init; }

    /// <summary>Published service name, when auto-published.</summary>
    public string? ServiceName { get; init; }

    /// <summary>Published layer identifier, when auto-published.</summary>
    public int? PublishedLayerId { get; init; }

    /// <summary>Detected dataset file format.</summary>
    public DatasetFileFormat Format { get; init; } = DatasetFileFormat.Unknown;

    /// <summary>UTC timestamp when the job started.</summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>UTC timestamp when the job reached a terminal status.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Elapsed job duration.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Error message when the job failed.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Machine-readable error code when the job failed.</summary>
    public string? ErrorCode { get; init; }

    /// <summary>Non-fatal warnings accumulated by the job.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Human-readable current execution phase.</summary>
    public string? CurrentPhase { get; init; }

    /// <summary>Execution runner name.</summary>
    public string? Runner { get; init; }

    /// <summary>Worker instance identifier.</summary>
    public string? InstanceId { get; init; }
}

/// <summary>Unified outcome of a synchronous or background dataset import call.</summary>
public sealed record DatasetImportOutcome
{
    /// <summary>Whether the server queued the import as a background job (HTTP 202).</summary>
    public bool IsBackgroundJob { get; init; }

    /// <summary>Synchronous import result when the server completed inline (HTTP 200).</summary>
    public DatasetImportResult? Result { get; init; }

    /// <summary>Background acceptance payload when the server returned HTTP 202.</summary>
    public DatasetImportAcceptedJob? AcceptedJob { get; init; }

    /// <summary>Terminal job progress when a background job was polled to completion.</summary>
    public DatasetImportJobProgress? JobProgress { get; init; }

    /// <summary>Whether the import completed successfully (either inline or via background job).</summary>
    public bool Succeeded => IsBackgroundJob
        ? JobProgress?.Status == DatasetImportStatus.Completed
        : Result?.Success == true;
}

/// <summary>Response returned when cancellation of a dataset import job is requested.</summary>
public sealed record DatasetImportCancelResponse
{
    /// <summary>Cancelled import job identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>Human-readable cancellation acknowledgement.</summary>
    public required string Message { get; init; }
}

internal sealed record ActiveDatasetImportJobsPayload
{
    public DatasetImportJobProgress[] Jobs { get; init; } = [];
}
