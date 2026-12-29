// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Well-known built-in export format tokens accepted by the server layer export endpoint.</summary>
public static class LayerExportFormats
{
    /// <summary>Comma-separated values export (<c>csv</c>).</summary>
    public const string Csv = "csv";

    /// <summary>Zipped Shapefile export (<c>shapefile</c>).</summary>
    public const string Shapefile = "shapefile";

    /// <summary>OGC GeoPackage export (<c>gpkg</c>).</summary>
    public const string GeoPackage = "gpkg";

    /// <summary>GeoParquet columnar export (<c>geoparquet</c>).</summary>
    public const string GeoParquet = "geoparquet";
}

/// <summary>Axis-aligned bounding box filter (<c>xmin,ymin,xmax,ymax</c>) for layer export requests.</summary>
public sealed record LayerExportBoundingBox
{
    /// <summary>Minimum X coordinate.</summary>
    public required double XMin { get; init; }

    /// <summary>Minimum Y coordinate.</summary>
    public required double YMin { get; init; }

    /// <summary>Maximum X coordinate.</summary>
    public required double XMax { get; init; }

    /// <summary>Maximum Y coordinate.</summary>
    public required double YMax { get; init; }

    internal string ToQueryValue()
    {
        if (!double.IsFinite(XMin) || !double.IsFinite(YMin) || !double.IsFinite(XMax) || !double.IsFinite(YMax))
        {
            throw new ArgumentException("Bounding box coordinates must be finite numbers.");
        }

        if (XMin >= XMax || YMin >= YMax)
        {
            throw new ArgumentException("Bounding box requires XMin < XMax and YMin < YMax.");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{XMin},{YMin},{XMax},{YMax}");
    }
}

/// <summary>Request parameters for exporting a published layer via <c>GET /api/v1/admin/services/{serviceName}/layers/{layerId}/export</c>.</summary>
public sealed record LayerExportRequest
{
    /// <summary>Default maximum bytes allowed for a single export download stream (256 MiB).</summary>
    public const long DefaultMaxDownloadBytes = 256L * 1024 * 1024;

    /// <summary>Published service name.</summary>
    public required string ServiceName { get; init; }

    /// <summary>Zero-based layer index within the service.</summary>
    public required int LayerId { get; init; }

    /// <summary>Target export format token (see <see cref="LayerExportFormats"/> or a server-advertised plugin format).</summary>
    public required string Format { get; init; }

    /// <summary>Optional SQL WHERE filter expression.</summary>
    public string? Where { get; init; }

    /// <summary>Optional bounding box filter.</summary>
    public LayerExportBoundingBox? BoundingBox { get; init; }

    /// <summary>Optional attribute field names to project into the exported dataset.</summary>
    public IReadOnlyList<string>? OutFields { get; init; }

    /// <summary>Optional output spatial reference SRID.</summary>
    public int? OutputSrid { get; init; }

    /// <summary>Whether to poll a 202-Accepted export operation and download its artifact automatically.</summary>
    public bool WaitForCompletion { get; init; } = true;

    /// <summary>Optional polling interval and timeout when waiting for an asynchronous export operation.</summary>
    public DatasetJobPollOptions? PollOptions { get; init; }

    /// <summary>Maximum bytes permitted when streaming the exported artifact; defaults to <see cref="DefaultMaxDownloadBytes"/>.</summary>
    public long MaxDownloadBytes { get; init; } = DefaultMaxDownloadBytes;
}

/// <summary>Lifecycle status of an asynchronous layer export operation.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<LayerExportJobStatus>))]
public enum LayerExportJobStatus
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown = -1,

    /// <summary>Export operation is queued waiting for a worker.</summary>
    Queued = 0,

    /// <summary>Export operation is writing features to the output format.</summary>
    Processing = 1,

    /// <summary>Export operation completed and its artifact is ready to download.</summary>
    Completed = 2,

    /// <summary>Export operation failed.</summary>
    Failed = 3,

    /// <summary>Export operation was cancelled.</summary>
    Cancelled = 4,
}

/// <summary>Acknowledgement returned with HTTP 202 when a large layer export is queued asynchronously.</summary>
public sealed record LayerExportAcceptedJob
{
    /// <summary>Operation identifier used to poll or cancel the export job.</summary>
    public required string OperationId { get; init; }

    /// <summary>Human-readable acceptance message.</summary>
    public required string Message { get; init; }

    /// <summary>Estimated total number of features queued for export.</summary>
    public long TotalFeatures { get; init; }

    /// <summary>Relative status polling URL for the operation.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The async export JSON contract represents status URLs as relative strings.")]
    public required string StatusUrl { get; init; }
}

/// <summary>Progress snapshot of an asynchronous layer export operation.</summary>
public sealed record LayerExportJobProgress
{
    /// <summary>Export operation identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>Requested export format token.</summary>
    public required string Format { get; init; }

    /// <summary>Published service name.</summary>
    public required string ServiceName { get; init; }

    /// <summary>Zero-based layer index within the service.</summary>
    public int ServiceLayerIndex { get; init; }

    /// <summary>Current operation lifecycle status.</summary>
    public LayerExportJobStatus Status { get; init; } = LayerExportJobStatus.Unknown;

    /// <summary>Total number of features to export.</summary>
    public long TotalFeatures { get; init; }

    /// <summary>Number of features written so far.</summary>
    public long ProcessedFeatures { get; init; }

    /// <summary>Final output file size in bytes once completed.</summary>
    public long OutputSizeBytes { get; init; }

    /// <summary>Download URL populated once the operation reaches <see cref="LayerExportJobStatus.Completed"/>.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The export progress JSON contract represents download URLs as strings.")]
    public string? DownloadUrl { get; init; }

    /// <summary>UTC timestamp when the export started.</summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>UTC timestamp when the export reached a terminal status.</summary>
    public DateTimeOffset? CompletedAt { get; init; }

    /// <summary>Elapsed export duration.</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Completion percentage between 0 and 100, when computable.</summary>
    public double? PercentComplete { get; init; }

    /// <summary>Error message when the export failed.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Non-fatal warnings accumulated during export.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Human-readable current execution phase.</summary>
    public string? CurrentPhase { get; init; }
}

/// <summary>Response returned when cancellation of an export operation is requested.</summary>
public sealed record LayerExportCancelResponse
{
    /// <summary>Cancelled operation identifier.</summary>
    public required string OperationId { get; init; }

    /// <summary>Human-readable cancellation acknowledgement.</summary>
    public required string Message { get; init; }
}

/// <summary>Disposable streaming result returned by <see cref="IHonuaAdminExportClient.ExportLayerAsync"/>.</summary>
public sealed class LayerExportResult : IDisposable, IAsyncDisposable
{
    private readonly Stream? _content;

    internal LayerExportResult(Stream? content = null)
    {
        _content = content;
    }

    /// <summary>Bounded export payload stream owned by this result, or <see langword="null"/> when <see cref="IsQueued"/> is <see langword="true"/>.</summary>
    public Stream? Content => _content;

    /// <summary>Response media type of the downloaded export, when available.</summary>
    public string? ContentType { get; internal init; }

    /// <summary>File name from <c>Content-Disposition</c> without any path, or <see langword="null"/> when the server sent no usable name.</summary>
    public string? FileName { get; internal init; }

    /// <summary>Advertised content length in bytes, when reported by the server.</summary>
    public long? ContentLength { get; internal init; }

    /// <summary>Whether the export was queued asynchronously without waiting for completion.</summary>
    public bool IsQueued { get; internal init; }

    /// <summary>Async acceptance details when the server returned HTTP 202.</summary>
    public LayerExportAcceptedJob? AcceptedJob { get; internal init; }

    /// <summary>Final operation progress when an asynchronous export was polled to completion.</summary>
    public LayerExportJobProgress? JobProgress { get; internal init; }

    /// <summary>Disposes the owned export stream and underlying HTTP response.</summary>
    public void Dispose() => _content?.Dispose();

    /// <summary>Asynchronously disposes the owned export stream and underlying HTTP response.</summary>
    public ValueTask DisposeAsync() => _content is not null ? _content.DisposeAsync() : ValueTask.CompletedTask;
}
