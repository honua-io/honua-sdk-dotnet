// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Query parameters for requesting historical ops-health rollups.</summary>
public sealed record OpsHealthHistoryQuery
{
    /// <summary>Optional lookback window expression such as 1h, 6h, 24h, or 7d.</summary>
    public string? Window { get; init; }

    /// <summary>Optional rollup bucket resolution such as 1m, 5m, or 1h.</summary>
    public string? Resolution { get; init; }

    /// <summary>Whether to break series down per replica instead of cluster-merged.</summary>
    public bool? PerReplica { get; init; }
}

/// <summary>Historical ops-health latency and vitals rollup response.</summary>
public sealed record OpsHealthHistoryResponse
{
    /// <summary>Timestamp when the history response was generated.</summary>
    [JsonPropertyName("generatedAt")]
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Effective bucket resolution used by the server.</summary>
    [JsonPropertyName("resolution")]
    public string Resolution { get; init; } = string.Empty;

    /// <summary>Effective window duration in seconds after retention clamping.</summary>
    [JsonPropertyName("windowSeconds")]
    public double WindowSeconds { get; init; }

    /// <summary>Inclusive start timestamp of the returned window.</summary>
    [JsonPropertyName("from")]
    public DateTimeOffset From { get; init; }

    /// <summary>Inclusive end timestamp of the returned window.</summary>
    [JsonPropertyName("to")]
    public DateTimeOffset To { get; init; }

    /// <summary>Whether series are broken down per replica.</summary>
    [JsonPropertyName("perReplica")]
    public bool PerReplica { get; init; }

    /// <summary>Latency time series grouped by protocol and optional replica.</summary>
    [JsonPropertyName("latency")]
    public IReadOnlyList<OpsHealthHistoryLatencySeries> Latency { get; init; } = [];

    /// <summary>Vitals rollup points over the requested window.</summary>
    [JsonPropertyName("vitals")]
    public IReadOnlyList<OpsHealthHistoryVitalsPoint> Vitals { get; init; } = [];
}

/// <summary>Latency rollup series for one protocol and optional replica.</summary>
public sealed record OpsHealthHistoryLatencySeries
{
    /// <summary>Protocol name.</summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; init; } = string.Empty;

    /// <summary>Replica identifier, or null when cluster-merged.</summary>
    [JsonPropertyName("replicaId")]
    public string? ReplicaId { get; init; }

    /// <summary>Ordered bucket points for this latency series.</summary>
    [JsonPropertyName("points")]
    public IReadOnlyList<OpsHealthHistoryLatencyPoint> Points { get; init; } = [];
}

/// <summary>Single time bucket of serving latency and error metrics.</summary>
public sealed record OpsHealthHistoryLatencyPoint
{
    /// <summary>Start timestamp of the rollup bucket.</summary>
    [JsonPropertyName("bucketStart")]
    public DateTimeOffset BucketStart { get; init; }

    /// <summary>Total requests observed in this bucket.</summary>
    [JsonPropertyName("requestCount")]
    public long RequestCount { get; init; }

    /// <summary>Total HTTP 5xx or equivalent server errors in this bucket.</summary>
    [JsonPropertyName("errorCount")]
    public long ErrorCount { get; init; }

    /// <summary>Error ratio in this bucket.</summary>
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

    /// <summary>Maximum latency in milliseconds.</summary>
    [JsonPropertyName("maxMs")]
    public double MaxMs { get; init; }
}

/// <summary>Single time bucket of cluster or replica operational vitals.</summary>
public sealed record OpsHealthHistoryVitalsPoint
{
    /// <summary>Start timestamp of the rollup bucket.</summary>
    [JsonPropertyName("bucketStart")]
    public DateTimeOffset BucketStart { get; init; }

    /// <summary>Replica identifier, or null when cluster-merged.</summary>
    [JsonPropertyName("replicaId")]
    public string? ReplicaId { get; init; }

    /// <summary>Overall health status observed during this bucket.</summary>
    [JsonPropertyName("overallStatus")]
    public string OverallStatus { get; init; } = string.Empty;

    /// <summary>Total active geoprocessing jobs observed during this bucket.</summary>
    [JsonPropertyName("gpQueueTotal")]
    public int GpQueueTotal { get; init; }

    /// <summary>Geoprocessing queue breakdown keyed by status and backend.</summary>
    [JsonPropertyName("gpQueueBreakdown")]
    public IReadOnlyDictionary<string, int> GpQueueBreakdown { get; init; } = new Dictionary<string, int>();

    /// <summary>Pending alert deliveries observed during this bucket.</summary>
    [JsonPropertyName("alertPending")]
    public long? AlertPending { get; init; }

    /// <summary>Dead-lettered alert deliveries observed during this bucket.</summary>
    [JsonPropertyName("alertDeadLettered")]
    public long? AlertDeadLettered { get; init; }

    /// <summary>Database connection-pool utilization observed during this bucket.</summary>
    [JsonPropertyName("dbPoolUtilization")]
    public double? DbPoolUtilization { get; init; }

    /// <summary>Active database connections observed during this bucket.</summary>
    [JsonPropertyName("dbActiveConnections")]
    public int DbActiveConnections { get; init; }

    /// <summary>Database buffer cache hit ratio observed during this bucket.</summary>
    [JsonPropertyName("cacheHitRatio")]
    public double CacheHitRatio { get; init; }

    /// <summary>Database error rate observed during this bucket, or null when not measured.</summary>
    [JsonPropertyName("errorRate")]
    public double? ErrorRate { get; init; }
}
