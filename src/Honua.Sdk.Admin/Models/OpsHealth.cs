// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Consolidated operational health snapshot returned by the ops-health endpoint.</summary>
public sealed record OpsHealthSnapshotResponse
{
    /// <summary>Server task or instance identifier that assembled the snapshot.</summary>
    [JsonPropertyName("taskId")]
    public string? TaskId { get; init; }

    /// <summary>Evidence freshness and completeness posture for the snapshot.</summary>
    [JsonPropertyName("evidencePosture")]
    public OpsEvidencePosture? EvidencePosture { get; init; }

    /// <summary>Timestamp when the snapshot was generated.</summary>
    [JsonPropertyName("generatedAt")]
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Overall health status such as Healthy, Degraded, or Unhealthy.</summary>
    [JsonPropertyName("overallStatus")]
    public string OverallStatus { get; init; } = string.Empty;

    /// <summary>ASP.NET Core health-check rollup.</summary>
    [JsonPropertyName("health")]
    public OpsHealthChecks? Health { get; init; }

    /// <summary>Per-protocol serving latency and error-rate summary.</summary>
    [JsonPropertyName("servingLatency")]
    public OpsServingLatency? ServingLatency { get; init; }

    /// <summary>Geoprocessing active queue depth summary.</summary>
    [JsonPropertyName("geoprocessing")]
    public OpsGeoprocessingQueue? Geoprocessing { get; init; }

    /// <summary>Alert dispatcher backlog and channel summary.</summary>
    [JsonPropertyName("alertDispatch")]
    public OpsAlertDispatch? AlertDispatch { get; init; }

    /// <summary>Coordinated deployment readiness summary.</summary>
    [JsonPropertyName("deploy")]
    public OpsDeployReadiness? Deploy { get; init; }

    /// <summary>Health summaries for managed deployment targets.</summary>
    [JsonPropertyName("managedTargets")]
    public IReadOnlyList<OpsManagedTargetHealth> ManagedTargets { get; init; } = [];

    /// <summary>Database connection-pool and cache health summary.</summary>
    [JsonPropertyName("database")]
    public OpsDatabaseHealth? Database { get; init; }
}

/// <summary>Health summary for a managed deployment target.</summary>
public sealed record OpsManagedTargetHealth
{
    /// <summary>Managed target identifier.</summary>
    [JsonPropertyName("targetId")]
    public string TargetId { get; init; } = string.Empty;

    /// <summary>Whether the managed target was reachable.</summary>
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    /// <summary>Timestamp when target health was observed.</summary>
    [JsonPropertyName("observedAt")]
    public DateTimeOffset? ObservedAt { get; init; }

    /// <summary>Reported target health status.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; init; }

    /// <summary>Running container image reference, if reported.</summary>
    [JsonPropertyName("runningImage")]
    public string? RunningImage { get; init; }

    /// <summary>Running image digest or identifier, if reported.</summary>
    [JsonPropertyName("imageId")]
    public string? ImageId { get; init; }

    /// <summary>Running Honua server version on the target, if reported.</summary>
    [JsonPropertyName("serverVersion")]
    public string? ServerVersion { get; init; }

    /// <summary>Per-service health entries on the managed target.</summary>
    [JsonPropertyName("services")]
    public IReadOnlyList<OpsHealthCheckEntry> Services { get; init; } = [];
}

/// <summary>Rollup of server health-check entries.</summary>
public sealed record OpsHealthChecks
{
    /// <summary>Aggregate health-check status.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Total health-check execution duration in milliseconds.</summary>
    [JsonPropertyName("totalDurationMs")]
    public double TotalDurationMs { get; init; }

    /// <summary>Individual health-check entries.</summary>
    [JsonPropertyName("entries")]
    public IReadOnlyList<OpsHealthCheckEntry> Entries { get; init; } = [];
}

/// <summary>Result of a single health check or managed service probe.</summary>
public sealed record OpsHealthCheckEntry
{
    /// <summary>Optional output-store attestation attributes.</summary>
    [JsonPropertyName("outputStoreAttestation")]
    public IReadOnlyDictionary<string, string>? OutputStoreAttestation { get; init; }

    /// <summary>Health check or service name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Health check status.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Optional diagnostic description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Probe execution duration in milliseconds.</summary>
    [JsonPropertyName("durationMs")]
    public double DurationMs { get; init; }
}

/// <summary>Per-protocol serving latency snapshot across a sampling window.</summary>
public sealed record OpsServingLatency
{
    /// <summary>Observation window duration in seconds.</summary>
    [JsonPropertyName("windowSeconds")]
    public double WindowSeconds { get; init; }

    /// <summary>Per-protocol latency and error summaries.</summary>
    [JsonPropertyName("protocols")]
    public IReadOnlyList<OpsServingLatencyProtocol> Protocols { get; init; } = [];

    /// <summary>Count of cluster replicas represented when cluster-aggregated.</summary>
    [JsonPropertyName("clusterReplicaCount")]
    public int? ClusterReplicaCount { get; init; }
}

/// <summary>Serving latency and error metrics for a single protocol.</summary>
public sealed record OpsServingLatencyProtocol
{
    /// <summary>Protocol name.</summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; init; } = string.Empty;

    /// <summary>Total request count in the window.</summary>
    [JsonPropertyName("requestCount")]
    public long RequestCount { get; init; }

    /// <summary>Count of HTTP 5xx or equivalent server errors.</summary>
    [JsonPropertyName("errorCount")]
    public long ErrorCount { get; init; }

    /// <summary>Error ratio over the window.</summary>
    [JsonPropertyName("errorRate")]
    public double ErrorRate { get; init; }

    /// <summary>50th-percentile latency in milliseconds.</summary>
    [JsonPropertyName("p50Ms")]
    public double P50Ms { get; init; }

    /// <summary>95th-percentile latency in milliseconds.</summary>
    [JsonPropertyName("p95Ms")]
    public double P95Ms { get; init; }

    /// <summary>99th-percentile latency in milliseconds.</summary>
    [JsonPropertyName("p99Ms")]
    public double P99Ms { get; init; }

    /// <summary>Maximum observed latency in milliseconds.</summary>
    [JsonPropertyName("maxMs")]
    public double MaxMs { get; init; }
}

/// <summary>Active geoprocessing job queue summary.</summary>
public sealed record OpsGeoprocessingQueue
{
    /// <summary>Total count of active non-terminal jobs.</summary>
    [JsonPropertyName("totalActive")]
    public int TotalActive { get; init; }

    /// <summary>Whether the geoprocessing queue store was reachable.</summary>
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    /// <summary>Active job counts grouped by status and backend.</summary>
    [JsonPropertyName("buckets")]
    public IReadOnlyList<OpsGeoprocessingQueueBucket> Buckets { get; init; } = [];
}

/// <summary>Active geoprocessing job count for a single status and backend pair.</summary>
public sealed record OpsGeoprocessingQueueBucket
{
    /// <summary>Non-terminal job status such as Queued, Provisioning, or Running.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Execution backend identifier.</summary>
    [JsonPropertyName("backend")]
    public string Backend { get; init; } = string.Empty;

    /// <summary>Number of active jobs in this bucket.</summary>
    [JsonPropertyName("count")]
    public int Count { get; init; }
}

/// <summary>Alert dispatcher runtime and backlog summary.</summary>
public sealed record OpsAlertDispatch
{
    /// <summary>Whether the background alert dispatcher loop is running.</summary>
    [JsonPropertyName("dispatcherRunning")]
    public bool DispatcherRunning { get; init; }

    /// <summary>Whether alert dispatching is enabled in configuration.</summary>
    [JsonPropertyName("dispatcherEnabled")]
    public bool DispatcherEnabled { get; init; }

    /// <summary>Whether the most recent backlog store poll failed.</summary>
    [JsonPropertyName("storagePollFailing")]
    public bool StoragePollFailing { get; init; }

    /// <summary>Timestamp of the most recent dispatcher poll.</summary>
    [JsonPropertyName("lastPollAt")]
    public DateTimeOffset? LastPollAt { get; init; }

    /// <summary>Timestamp when backlog counts were last observed.</summary>
    [JsonPropertyName("backlogObservedAt")]
    public DateTimeOffset? BacklogObservedAt { get; init; }

    /// <summary>Total pending alert deliveries.</summary>
    [JsonPropertyName("pendingCount")]
    public long? PendingCount { get; init; }

    /// <summary>Total dead-lettered alert deliveries.</summary>
    [JsonPropertyName("deadLetteredCount")]
    public long? DeadLetteredCount { get; init; }

    /// <summary>Total alert deliveries currently retrying.</summary>
    [JsonPropertyName("retryingCount")]
    public long? RetryingCount { get; init; }

    /// <summary>Age in seconds of the oldest pending alert delivery.</summary>
    [JsonPropertyName("oldestItemAgeSeconds")]
    public long? OldestItemAgeSeconds { get; init; }

    /// <summary>Per-channel alert backlog breakdown.</summary>
    [JsonPropertyName("channels")]
    public IReadOnlyList<OpsAlertDispatchChannel> Channels { get; init; } = [];
}

/// <summary>Alert delivery backlog counts for a single channel.</summary>
public sealed record OpsAlertDispatchChannel
{
    /// <summary>Alert delivery channel name.</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = string.Empty;

    /// <summary>Whether delivery on this channel is currently paused.</summary>
    [JsonPropertyName("paused")]
    public bool Paused { get; init; }

    /// <summary>Pending delivery count on this channel.</summary>
    [JsonPropertyName("pendingCount")]
    public long PendingCount { get; init; }

    /// <summary>Retrying delivery count on this channel.</summary>
    [JsonPropertyName("retryingCount")]
    public long RetryingCount { get; init; }

    /// <summary>Dead-lettered delivery count on this channel.</summary>
    [JsonPropertyName("deadLetteredCount")]
    public long DeadLetteredCount { get; init; }

    /// <summary>Age in seconds of the oldest pending item on this channel.</summary>
    [JsonPropertyName("oldestItemAgeSeconds")]
    public long OldestItemAgeSeconds { get; init; }
}

/// <summary>Coordinated deployment readiness and platform release skew summary.</summary>
public sealed record OpsDeployReadiness
{
    /// <summary>Readiness status string.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Whether the instance is ready for coordinated deployment.</summary>
    [JsonPropertyName("readyForCoordinatedDeploy")]
    public bool ReadyForCoordinatedDeploy { get; init; }

    /// <summary>Count of pending database migrations.</summary>
    [JsonPropertyName("pendingMigrationsCount")]
    public int PendingMigrationsCount { get; init; }

    /// <summary>Count of pending contract-phase migration scripts.</summary>
    [JsonPropertyName("pendingContractScriptsCount")]
    public int PendingContractScriptsCount { get; init; }

    /// <summary>Platform release alignment metadata.</summary>
    [JsonPropertyName("platformRelease")]
    public OpsPlatformRelease? PlatformRelease { get; init; }
}

/// <summary>Platform release co-versioning status across components.</summary>
public sealed record OpsPlatformRelease
{
    /// <summary>Declared platform release version, if any.</summary>
    [JsonPropertyName("releaseVersion")]
    public string? ReleaseVersion { get; init; }

    /// <summary>Whether a platform release manifest is declared.</summary>
    [JsonPropertyName("releaseDeclared")]
    public bool ReleaseDeclared { get; init; }

    /// <summary>Whether all observed components match the declared release.</summary>
    [JsonPropertyName("isCoVersioned")]
    public bool IsCoVersioned { get; init; }

    /// <summary>Identifiers of components skewed from the declared release.</summary>
    [JsonPropertyName("skewedIds")]
    public IReadOnlyList<string> SkewedIds { get; init; } = [];
}

/// <summary>Database connection-pool, cache, and error health metrics.</summary>
public sealed record OpsDatabaseHealth
{
    /// <summary>Connection pool utilization ratio, when measured.</summary>
    [JsonPropertyName("connectionPoolUtilization")]
    public double? ConnectionPoolUtilization { get; init; }

    /// <summary>Whether connection-pool telemetry is available.</summary>
    [JsonPropertyName("hasConnectionPoolData")]
    public bool HasConnectionPoolData { get; init; }

    /// <summary>Active database connections.</summary>
    [JsonPropertyName("activeConnections")]
    public int ActiveConnections { get; init; }

    /// <summary>Count of connection acquisition timeouts.</summary>
    [JsonPropertyName("connectionAcquisitionTimeouts")]
    public long ConnectionAcquisitionTimeouts { get; init; }

    /// <summary>Count of connection acquisition failures.</summary>
    [JsonPropertyName("connectionAcquisitionFailures")]
    public long ConnectionAcquisitionFailures { get; init; }

    /// <summary>Buffer cache hit ratio.</summary>
    [JsonPropertyName("cacheHitRatio")]
    public double CacheHitRatio { get; init; }

    /// <summary>Buffer cache lookups behind the hit ratio.</summary>
    [JsonPropertyName("cacheLookups")]
    public long CacheLookups { get; init; }

    /// <summary>Database query error rate, or null when not measured.</summary>
    [JsonPropertyName("errorRate")]
    public double? ErrorRate { get; init; }
}
