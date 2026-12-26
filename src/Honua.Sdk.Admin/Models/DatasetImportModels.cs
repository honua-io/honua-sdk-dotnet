// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Polling interval and overall timeout for background dataset import and export jobs.</summary>
public sealed record DatasetJobPollOptions
{
    /// <summary>Default polling options (2-second interval, 30-minute timeout).</summary>
    public static DatasetJobPollOptions Default { get; } = new();

    /// <summary>Delay between job status polls.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Maximum time to wait for a terminal job status before throwing <see cref="TimeoutException"/>.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(30);

    internal void Validate()
    {
        if (PollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(PollInterval), PollInterval, "PollInterval must be greater than zero.");
        }

        var maxTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
        if (Timeout <= TimeSpan.Zero || Timeout > maxTimeout)
        {
            throw new ArgumentOutOfRangeException(nameof(Timeout), Timeout, "Timeout must be positive and at most ~49.7 days.");
        }
    }
}

/// <summary>Geospatial vector file formats supported by the server import endpoints.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<DatasetFileFormat>))]
public enum DatasetFileFormat
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown = -1,

    /// <summary>GeoJSON format.</summary>
    GeoJson = 0,

    /// <summary>Zipped Shapefile archive.</summary>
    Shapefile = 1,

    /// <summary>OGC GeoPackage database.</summary>
    GeoPackage = 2,

    /// <summary>GPS Exchange Format.</summary>
    Gpx = 3,

    /// <summary>Keyhole Markup Language.</summary>
    Kml = 4,

    /// <summary>Geography Markup Language.</summary>
    Gml = 5,

    /// <summary>Well-Known Text geometry file.</summary>
    Wkt = 6,

    /// <summary>Comma-separated values with coordinates or WKT geometry.</summary>
    Csv = 7,

    /// <summary>Zipped File Geodatabase archive.</summary>
    FileGdb = 9,

    /// <summary>FlatGeobuf binary format.</summary>
    FlatGeobuf = 10,

    /// <summary>GeoParquet columnar format.</summary>
    GeoParquet = 11,

    /// <summary>GeoServices JSON feature set.</summary>
    GeoServicesJson = 12,

    /// <summary>Well-Known Binary geometry file.</summary>
    Wkb = 13,
}

/// <summary>Geometry validation mode advertised by server import limits.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<DatasetImportGeometryValidityMode>))]
public enum DatasetImportGeometryValidityMode
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown = -1,

    /// <summary>Accept geometries without rejecting invalid topologies.</summary>
    Accept = 0,

    /// <summary>Reject invalid geometries.</summary>
    Strict = 1,

    /// <summary>Attempt to repair invalid geometries during import.</summary>
    Repair = 2,
}

/// <summary>Severity of a dataset import validation diagnostic.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<DatasetImportValidationSeverity>))]
public enum DatasetImportValidationSeverity
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown = -1,

    /// <summary>Blocking validation error.</summary>
    Error = 0,

    /// <summary>Non-fatal validation warning.</summary>
    Warning = 1,
}

/// <summary>Controls how a dataset import handles an existing target table.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DatasetImportLoadMode>))]
public enum DatasetImportLoadMode
{
    /// <summary>Create a new table and refuse the import with HTTP 409 if the target table already exists.</summary>
    CreateOnly = 0,

    /// <summary>Append imported features into an existing target table.</summary>
    Append = 1,

    /// <summary>Replace the existing target table atomically with the imported features.</summary>
    Replace = 2,
}

/// <summary>Request parameters for importing a geospatial dataset from a stream, local file, or public URL.</summary>
public sealed record DatasetImportRequest
{
    /// <summary>Target PostgreSQL table name (letters, digits, and underscores).</summary>
    public required string TableName { get; init; }

    /// <summary>Source content stream for multipart upload; the caller retains ownership of the stream.</summary>
    public Stream? Content { get; init; }

    /// <summary>Local file path to open and stream via multipart upload.</summary>
    public string? FilePath { get; init; }

    /// <summary>Public HTTP or HTTPS URL to import via <c>/api/v1/admin/import/upload-url</c>.</summary>
    public Uri? SourceUrl { get; init; }

    /// <summary>File name (including extension) sent to the server; required when using <see cref="Content"/>.</summary>
    public string? FileName { get; init; }

    /// <summary>Optional MIME content type for multipart uploads; defaults to <c>application/octet-stream</c>.</summary>
    public string? ContentType { get; init; }

    /// <summary>Optional target database schema name.</summary>
    public string? TargetSchema { get; init; }

    /// <summary>Optional source spatial reference SRID override.</summary>
    public int? SourceSrid { get; init; }

    /// <summary>Optional source layer name for multi-layer archives such as GeoPackage or FileGDB (multipart uploads only).</summary>
    public string? SourceLayer { get; init; }

    /// <summary>Optional target spatial reference SRID for reprojection.</summary>
    public int? TargetSrid { get; init; }

    /// <summary>Optional datum transformation WKID.</summary>
    public int? DatumTransformationWkid { get; init; }

    /// <summary>Optional datum transformation name.</summary>
    public string? DatumTransformationName { get; init; }

    /// <summary>Optional coordinate epoch as a finite decimal year.</summary>
    public double? CoordinateEpoch { get; init; }

    /// <summary>Optional client-supplied upload operation identifier for multipart uploads.</summary>
    public string? UploadId { get; init; }

    /// <summary>Optional load mode controlling how an existing target table is handled; omitted when unset.</summary>
    public DatasetImportLoadMode? LoadMode { get; init; }

    /// <summary>Whether to force background job execution regardless of file size.</summary>
    public bool ForceBackground { get; init; }

    /// <summary>Whether to track upload progress on the server.</summary>
    public bool TrackProgress { get; init; }

    /// <summary>Whether to poll a 202-Accepted background job to completion automatically.</summary>
    public bool WaitForCompletion { get; init; } = true;

    /// <summary>Optional polling interval and timeout when waiting for a background import job.</summary>
    public DatasetJobPollOptions? PollOptions { get; init; }
}

/// <summary>Supported dataset import file extensions and human-readable descriptions.</summary>
public sealed record DatasetImportFormatsResponse
{
    /// <summary>Supported file extensions (for example <c>.geojson</c>, <c>.gpkg</c>, <c>.parquet</c>).</summary>
    public IReadOnlyList<string> SupportedExtensions { get; init; } = [];

    /// <summary>Human-readable descriptions keyed by file extension.</summary>
    public IReadOnlyDictionary<string, string> FormatDescriptions { get; init; } = new Dictionary<string, string>();
}

/// <summary>Server dataset import configuration limits returned by <c>GET /api/v1/admin/import/limits</c>.</summary>
public sealed record DatasetImportLimits
{
    /// <summary>Number of features written per database batch.</summary>
    public int BatchSize { get; init; }

    /// <summary>Maximum in-memory buffer size in bytes.</summary>
    public long MaxMemoryBytes { get; init; }

    /// <summary>File size threshold in bytes above which imports are queued as background jobs.</summary>
    public long BackgroundJobThresholdBytes { get; init; }

    /// <summary>Maximum object-store import size in bytes.</summary>
    public long MaxObjectStoreImportBytes { get; init; }

    /// <summary>Maximum file preview size in bytes.</summary>
    public long MaxPreviewSizeBytes { get; init; }

    /// <summary>Maximum features sampled during file preview.</summary>
    public int MaxPreviewFeatures { get; init; }

    /// <summary>Maximum features scanned when estimating total count during preview.</summary>
    public int MaxPreviewCountScan { get; init; }

    /// <summary>Stream read buffer size in bytes.</summary>
    public int StreamBufferSize { get; init; }

    /// <summary>Whether imports run inside database transactions.</summary>
    public bool UseTransactions { get; init; }

    /// <summary>Whether imports continue past recoverable feature errors.</summary>
    public bool ContinueOnError { get; init; }

    /// <summary>Maximum number of features allowed per file (0 means unlimited).</summary>
    public int MaxFeaturesPerFile { get; init; }

    /// <summary>Whether geometry validation is enabled.</summary>
    public bool ValidateGeometry { get; init; }

    /// <summary>Configured geometry validation mode.</summary>
    public DatasetImportGeometryValidityMode GeometryValidityMode { get; init; } = DatasetImportGeometryValidityMode.Unknown;

    /// <summary>Maximum vertices allowed per geometry.</summary>
    public int MaxVertices { get; init; }

    /// <summary>Maximum rings allowed per polygon.</summary>
    public int MaxRings { get; init; }

    /// <summary>Maximum Well-Known Binary geometry size in bytes.</summary>
    public long MaxWkbSize { get; init; }

    /// <summary>Maximum single feature payload size in bytes.</summary>
    public long MaxSingleFeatureBytes { get; init; }

    /// <summary>Maximum uncompressed archive entry size in bytes.</summary>
    public long MaxArchiveEntryBytes { get; init; }

    /// <summary>Maximum total uncompressed archive size in bytes.</summary>
    public long MaxArchiveExtractedBytes { get; init; }

    /// <summary>Maximum allowed archive compression ratio.</summary>
    public double MaxArchiveCompressionRatio { get; init; }

    /// <summary>Maximum number of entries allowed in an archive.</summary>
    public int MaxArchiveEntries { get; init; }

    /// <summary>Maximum concurrent background import jobs.</summary>
    public int MaxConcurrentBackgroundJobs { get; init; }

    /// <summary>Maximum queued background import jobs.</summary>
    public int MaxBackgroundJobQueueDepth { get; init; }

    /// <summary>Whether invalid geometries are skipped when repair fails.</summary>
    public bool SkipInvalidGeometry { get; init; }
}

internal sealed record DatasetUrlImportPayload
{
    public required string SourceUrl { get; init; }
    public string? FileName { get; init; }
    public required string TableName { get; init; }
    public string? TargetSchema { get; init; }
    public int? SourceSrid { get; init; }
    public int? DatumTransformationWkid { get; init; }
    public string? DatumTransformationName { get; init; }
    public double? CoordinateEpoch { get; init; }
    public int? TargetSrid { get; init; }
    public DatasetImportLoadMode? LoadMode { get; init; }
    public bool ForceBackground { get; init; }
    public bool TrackProgress { get; init; }
}
