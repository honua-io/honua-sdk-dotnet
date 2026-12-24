// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>
/// Request payload for publishing a PostGIS table as a layer.
/// </summary>
public sealed record PublishLayerRequest
{
    /// <summary>The namespace selector; null leaves publishing unscoped.</summary>
    [JsonPropertyName("namespace")]
    public string? Namespace { get; init; }

    /// <summary>The destination Folder; default preserves membership, explicit null selects Root.</summary>
    [JsonPropertyName("folderId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public OptionalString FolderId { get; init; }

    /// <summary>The immutable public Service name when supplied.</summary>
    [JsonPropertyName("publicName")]
    public string? PublicName { get; init; }

    /// <summary>
    /// Schema containing the source table.
    /// </summary>
    [JsonPropertyName("schema")]
    public required string Schema { get; init; }

    /// <summary>
    /// Source table name.
    /// </summary>
    [JsonPropertyName("table")]
    public required string Table { get; init; }

    /// <summary>
    /// Display name for the layer.
    /// </summary>
    [JsonPropertyName("layerName")]
    public required string LayerName { get; init; }

    /// <summary>
    /// Optional layer description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>
    /// Geometry column name.
    /// </summary>
    [JsonPropertyName("geometryColumn")]
    public string? GeometryColumn { get; init; }

    /// <summary>
    /// Geometry type (Point, Polygon, etc).
    /// </summary>
    [JsonPropertyName("geometryType")]
    public string? GeometryType { get; init; }

    /// <summary>
    /// Spatial reference identifier.
    /// </summary>
    [JsonPropertyName("srid")]
    public int? Srid { get; init; }

    /// <summary>
    /// Primary key field name.
    /// </summary>
    [JsonPropertyName("primaryKey")]
    public string? PrimaryKey { get; init; }

    /// <summary>
    /// Selected attribute fields to publish (empty means include all).
    /// </summary>
    [JsonPropertyName("fields")]
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>
    /// Optional service name (defaults to "default").
    /// </summary>
    [JsonPropertyName("serviceName")]
    public string? ServiceName { get; init; }

    /// <summary>
    /// Optional storage mode (source or managed). Omitted to preserve server defaults;
    /// edit capabilities require managed storage.
    /// </summary>
    [JsonPropertyName("storageMode")]
    public string? StorageMode { get; init; }

    /// <summary>
    /// Optional capabilities, such as Query, Create, Update and Delete.
    /// Omitted to preserve server defaults; an empty list is sent as supplied.
    /// </summary>
    [JsonPropertyName("capabilities")]
    public IReadOnlyList<string>? Capabilities { get; init; }

    /// <summary>
    /// Whether to enable the layer after publishing.
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;

    /// <summary>Polling interval and timeout when the server queues the publish as a background job.</summary>
    [JsonIgnore]
    public DatasetJobPollOptions? PollOptions { get; init; }
}

/// <summary>
/// Summary information about a published layer.
/// </summary>
public sealed class PublishedLayerSummary
{
    /// <summary>Storage layer identifier, used by the admin layer routes; protocol clients address the layer by <see cref="ServiceLayerIndex"/>.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>The layer identifier under the server's current wire name; reading either name sets both.</summary>
    [JsonPropertyName("storageLayerId")]
    public int StorageLayerId
    {
        get => LayerId;
        init => LayerId = value;
    }

    /// <summary>The layer's index within its service, counted from 0; gRPC, FeatureServer and layer metadata routes address the layer by it.</summary>
    [JsonPropertyName("serviceLayerIndex")]
    public int? ServiceLayerIndex { get; init; }

    /// <summary>
    /// Layer display name.
    /// </summary>
    [JsonPropertyName("layerName")]
    public string LayerName { get; init; } = string.Empty;

    /// <summary>
    /// Database schema containing the source table.
    /// </summary>
    [JsonPropertyName("schema")]
    public string Schema { get; init; } = string.Empty;

    /// <summary>
    /// Source table name.
    /// </summary>
    [JsonPropertyName("table")]
    public string Table { get; init; } = string.Empty;

    /// <summary>
    /// Optional layer description.
    /// </summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>
    /// Geometry type (Point, Polygon, etc).
    /// </summary>
    [JsonPropertyName("geometryType")]
    public string GeometryType { get; init; } = string.Empty;

    /// <summary>
    /// Spatial reference identifier.
    /// </summary>
    [JsonPropertyName("srid")]
    public int Srid { get; init; }

    /// <summary>
    /// Primary key field name.
    /// </summary>
    [JsonPropertyName("primaryKey")]
    public string? PrimaryKey { get; init; }

    /// <summary>
    /// Number of attribute fields published.
    /// </summary>
    [JsonPropertyName("fieldCount")]
    public int FieldCount { get; init; }

    /// <summary>
    /// Whether the layer is enabled.
    /// </summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    /// <summary>
    /// Service name the layer belongs to.
    /// </summary>
    [JsonPropertyName("serviceName")]
    public string ServiceName { get; init; } = string.Empty;
}

/// <summary>
/// Request payload for enabling/disabling a layer.
/// </summary>
public sealed record LayerEnabledRequest
{
    /// <summary>
    /// Whether the layer should be enabled.
    /// </summary>
    [JsonPropertyName("enabled")]
    public required bool Enabled { get; init; }
}

/// <summary>A layer publish the server queued as a background job because the table is large.</summary>
public sealed record LayerPublishAcceptedJob
{
    /// <summary>Background job identifier.</summary>
    [JsonPropertyName("jobId")]
    public required string JobId { get; init; }

    /// <summary>Server-relative URL of the job status.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The publish job JSON contract represents status URLs as relative strings.")]
    [JsonPropertyName("statusUrl")]
    public string? StatusUrl { get; init; }

    /// <summary>Source rows the job will publish.</summary>
    [JsonPropertyName("rowsTotal")]
    public long RowsTotal { get; init; }

    /// <summary>Job state when accepted.</summary>
    [JsonPropertyName("status")]
    public LayerPublishJobState Status { get; init; } = LayerPublishJobState.Unknown;
}

/// <summary>Progress and outcome of a background layer publish job.</summary>
public sealed record LayerPublishJobStatus
{
    /// <summary>Background job identifier.</summary>
    [JsonPropertyName("jobId")]
    public required string JobId { get; init; }

    /// <summary>Current job state.</summary>
    [JsonPropertyName("status")]
    public LayerPublishJobState Status { get; init; } = LayerPublishJobState.Unknown;

    /// <summary>Rows copied so far.</summary>
    [JsonPropertyName("rowsMaterialized")]
    public long RowsMaterialized { get; init; }

    /// <summary>Source rows the job will publish.</summary>
    [JsonPropertyName("rowsTotal")]
    public long RowsTotal { get; init; }

    /// <summary>Storage layer identifier of the published layer, once the job completes.</summary>
    [JsonPropertyName("storageLayerId")]
    public int? StorageLayerId { get; init; }

    /// <summary>Failure reason when the job failed.</summary>
    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; init; }

    /// <summary>Whether the job has stopped.</summary>
    [JsonIgnore]
    public bool IsTerminal => Status is LayerPublishJobState.Completed or LayerPublishJobState.Failed or LayerPublishJobState.Cancelled;
}

/// <summary>State of a background layer publish job.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<LayerPublishJobState>))]
public enum LayerPublishJobState
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown = -1,

    /// <summary>Waiting to run.</summary>
    Queued = 0,

    /// <summary>Copying rows.</summary>
    Processing = 1,

    /// <summary>The layer is published.</summary>
    Completed = 2,

    /// <summary>Nothing was published.</summary>
    Failed = 3,

    /// <summary>Cancelled before the layer was published.</summary>
    Cancelled = 4,
}
