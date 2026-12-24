// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.Printing;

/// <summary>Task metadata returned by the PrintingTools export task resource.</summary>
public sealed record PrintServiceInfo
{
    /// <summary>GPServer task name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Human-readable task display name.</summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    /// <summary>Declared GPServer input and output parameters.</summary>
    [JsonPropertyName("parameters")]
    public IReadOnlyList<PrintServiceParameterInfo> Parameters { get; init; } = [];
}

/// <summary>Parameter descriptor advertised in <see cref="PrintServiceInfo"/>.</summary>
public sealed record PrintServiceParameterInfo
{
    /// <summary>Parameter wire name.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>GPServer data type (for example <c>GPString</c> or <c>GPDataFile</c>).</summary>
    [JsonPropertyName("dataType")]
    public string? DataType { get; init; }

    /// <summary>Human-readable parameter label.</summary>
    [JsonPropertyName("displayName")]
    public string? DisplayName { get; init; }

    /// <summary>Parameter direction (input or output).</summary>
    [JsonPropertyName("direction")]
    public string? Direction { get; init; }

    /// <summary>Default parameter value, when advertised.</summary>
    [JsonPropertyName("defaultValue")]
    public string? DefaultValue { get; init; }

    /// <summary>Allowed choice values advertised for this edition (for example formats or templates).</summary>
    [JsonPropertyName("choiceList")]
    public IReadOnlyList<string>? ChoiceList { get; init; }
}

/// <summary>Layout template metadata returned by <c>Get Layout Templates Info Task</c>.</summary>
public sealed record PrintLayoutTemplateInfo
{
    /// <summary>Template identifier accepted by <c>Layout_Template</c>.</summary>
    [JsonPropertyName("layoutTemplate")]
    public string? LayoutTemplate { get; init; }

    /// <summary>Page width and height in <see cref="PageUnits"/>.</summary>
    [JsonPropertyName("pageSize")]
    public IReadOnlyList<double> PageSize { get; init; } = [];

    /// <summary>Units for <see cref="PageSize"/> and <see cref="MapFrameSize"/> (for example <c>inches</c>).</summary>
    [JsonPropertyName("pageUnits")]
    public string? PageUnits { get; init; }

    /// <summary>Map frame width and height in <see cref="PageUnits"/>.</summary>
    [JsonPropertyName("webMapFrameSize")]
    public IReadOnlyList<double> MapFrameSize { get; init; } = [];

    /// <summary>Visibility metadata for standard layout elements.</summary>
    [JsonPropertyName("layoutOptions")]
    public PrintLayoutTemplateOptions? LayoutOptions { get; init; }
}

/// <summary>Layout element visibility descriptors for a print template.</summary>
public sealed record PrintLayoutTemplateOptions
{
    /// <summary>Title text element visibility.</summary>
    [JsonPropertyName("titleText")]
    public PrintLayoutElementInfo? TitleText { get; init; }

    /// <summary>Legend element visibility.</summary>
    [JsonPropertyName("legendOptions")]
    public PrintLayoutElementInfo? LegendOptions { get; init; }

    /// <summary>Scale bar element visibility.</summary>
    [JsonPropertyName("scaleBarOptions")]
    public PrintLayoutElementInfo? ScaleBarOptions { get; init; }

    /// <summary>Copyright text element visibility.</summary>
    [JsonPropertyName("copyrightText")]
    public PrintLayoutElementInfo? CopyrightText { get; init; }
}

/// <summary>Descriptor for an individual element within a layout template.</summary>
public sealed record PrintLayoutElementInfo
{
    /// <summary>GeoServices layout element type identifier.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Whether the element is visible in this template.</summary>
    [JsonPropertyName("isVisible")]
    public bool IsVisible { get; init; }
}

/// <summary>Informational, warning, or error message reported by a print operation.</summary>
public sealed record PrintJobMessage
{
    /// <summary>GPServer message type (informative, warning, or error).</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Human-readable message text.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }
}

/// <summary>Output file parameter returned by synchronous JSON export or async job result retrieval.</summary>
public sealed record PrintOutputParameter
{
    /// <summary>Output parameter name (typically <c>Output_File</c>).</summary>
    public string? ParamName { get; init; }

    /// <summary>GPServer parameter data type (typically <c>GPDataFile</c>).</summary>
    public string? DataType { get; init; }

    /// <summary>Temporary download URL for the generated print artifact.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the PrintingTools JSON wire contract, which carries URLs as strings.")]
    public string? Url { get; init; }
}

/// <summary>JSON result returned by synchronous <c>POST .../execute</c> with <c>f=json</c>.</summary>
public sealed record PrintExportResult
{
    /// <summary>Output parameters produced by the export task.</summary>
    public IReadOnlyList<PrintOutputParameter> Results { get; init; } = [];

    /// <summary>Messages and warnings reported during export.</summary>
    public IReadOnlyList<PrintJobMessage> Messages { get; init; } = [];

    /// <summary>Download URL of the primary <c>Output_File</c> result, when present.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the PrintingTools JSON wire contract.")]
    public string? OutputUrl => Results.FirstOrDefault(r =>
            string.Equals(r.ParamName, "Output_File", StringComparison.OrdinalIgnoreCase))?.Url
        ?? (Results.Count > 0 ? Results[0].Url : null);
}

/// <summary>Submission receipt returned by <c>POST .../submitJob</c> (HTTP 202 Accepted).</summary>
public sealed record PrintJobSubmission
{
    /// <summary>Server-assigned print job identifier.</summary>
    [JsonPropertyName("jobId")]
    public string? JobId { get; init; }

    /// <summary>Initial GPServer job status (typically <see cref="PrintJobStatuses.Submitted"/>).</summary>
    [JsonPropertyName("jobStatus")]
    public string? JobStatus { get; init; }
}

/// <summary>Current status snapshot returned by <c>GET .../jobs/{jobId}</c>.</summary>
public sealed record PrintJobStatus
{
    /// <summary>Print job identifier.</summary>
    public string? JobId { get; init; }

    /// <summary>GPServer status string (see <see cref="PrintJobStatuses"/>).</summary>
    public string? JobStatus { get; init; }

    /// <summary>Status, warning, and error messages recorded for the job.</summary>
    public IReadOnlyList<PrintJobMessage> Messages { get; init; } = [];

    /// <summary>Relative parameter URL for <c>Output_File</c> when the job has succeeded.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the GPServer paramUrl wire field.")]
    public string? OutputParamUrl { get; init; }

    /// <summary>Whether the job succeeded (<see cref="PrintJobStatuses.Succeeded"/>).</summary>
    public bool IsSucceeded => string.Equals(JobStatus, PrintJobStatuses.Succeeded, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the job failed (<see cref="PrintJobStatuses.Failed"/>).</summary>
    public bool IsFailed => string.Equals(JobStatus, PrintJobStatuses.Failed, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the job was cancelled (<see cref="PrintJobStatuses.Cancelled"/>).</summary>
    public bool IsCancelled => string.Equals(JobStatus, PrintJobStatuses.Cancelled, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the server stopped the job because it ran too long (<see cref="PrintJobStatuses.TimedOut"/>).</summary>
    public bool IsTimedOut => string.Equals(JobStatus, PrintJobStatuses.TimedOut, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the job has reached a terminal state (succeeded, failed, cancelled or timed out).</summary>
    public bool IsTerminal => IsSucceeded || IsFailed || IsCancelled || IsTimedOut;
}

/// <summary>Polling interval, timeout, and iteration limits for waiting on an async print job.</summary>
public sealed record PrintJobPollOptions
{
    /// <summary>Default delay between consecutive job status checks (500 ms).</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>Default maximum wall-clock wait duration (5 minutes).</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Delay between consecutive status requests.</summary>
    public TimeSpan PollInterval { get; init; } = DefaultPollInterval;

    /// <summary>Maximum total elapsed time before timing out.</summary>
    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    /// <summary>Optional cap on the total number of status polls before timing out.</summary>
    public int? MaxPolls { get; init; }
}

/// <summary>Bounded binary print artifact owned and disposed by the caller.</summary>
public sealed class PrintOutputFile : IDisposable, IAsyncDisposable
{
    private readonly MemoryStream _buffer;
    private bool _disposed;

    internal PrintOutputFile(MemoryStream buffer, string? contentType, string? fileName)
    {
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
        ContentType = contentType;
        FileName = fileName;
        ContentLength = buffer.Length;
    }

    /// <summary>Readable artifact stream positioned at zero; disposed when this instance is disposed.</summary>
    public Stream Content
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer;
        }
    }

    /// <summary>Buffered artifact bytes.</summary>
    public ReadOnlyMemory<byte> Bytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer.TryGetBuffer(out var segment)
                ? segment.AsMemory()
                : _buffer.ToArray();
        }
    }

    /// <summary>Response media type (for example <c>application/pdf</c>, <c>image/png</c>, or <c>image/jpeg</c>).</summary>
    public string? ContentType { get; }

    /// <summary>Suggested filename from the response <c>Content-Disposition</c> header, when present.</summary>
    public string? FileName { get; }

    /// <summary>Buffered artifact length in bytes.</summary>
    public long ContentLength { get; }

    /// <summary>Releases the underlying buffered stream.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffer.Dispose();
    }

    /// <summary>Asynchronously releases the underlying buffered stream.</summary>
    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        return _buffer.DisposeAsync();
    }
}
