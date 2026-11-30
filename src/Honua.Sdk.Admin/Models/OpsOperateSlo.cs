// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Active deterministic findings rollup in an operate status response.</summary>
public sealed record OperateFindingsStatus
{
    /// <summary>Authoritative endpoint backing this rollup.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Total count of active findings.</summary>
    [JsonPropertyName("total")]
    public int Total { get; init; }

    /// <summary>Active finding counts keyed by severity.</summary>
    [JsonPropertyName("bySeverity")]
    public IReadOnlyDictionary<string, int> BySeverity { get; init; } = new Dictionary<string, int>();

    /// <summary>Top prioritized active finding summaries.</summary>
    [JsonPropertyName("top")]
    public IReadOnlyList<OperateFindingSummary> Top { get; init; } = [];
}

/// <summary>Compact summary of an active finding included in operate status.</summary>
public sealed record OperateFindingSummary
{
    /// <summary>Stable finding identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Rule identifier that produced the finding.</summary>
    [JsonPropertyName("rule")]
    public string Rule { get; init; } = string.Empty;

    /// <summary>Finding severity level.</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    /// <summary>Short operator-facing finding title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;
}

/// <summary>External telemetry backends rollup in an operate status response.</summary>
public sealed record OperateTelemetryBackendsStatus
{
    /// <summary>Authoritative endpoint backing this rollup.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Count of configured external telemetry backends.</summary>
    [JsonPropertyName("configured")]
    public int Configured { get; init; }

    /// <summary>Per-backend reachability entries.</summary>
    [JsonPropertyName("backends")]
    public IReadOnlyList<OperateTelemetryBackend> Backends { get; init; } = [];
}

/// <summary>Reachability posture for a single configured telemetry backend.</summary>
public sealed record OperateTelemetryBackend
{
    /// <summary>Telemetry backend connection identifier.</summary>
    [JsonPropertyName("connectionId")]
    public string ConnectionId { get; init; } = string.Empty;

    /// <summary>Telemetry provider kind.</summary>
    [JsonPropertyName("provider")]
    public string Provider { get; init; } = string.Empty;

    /// <summary>Current reachability posture.</summary>
    [JsonPropertyName("reachabilityPosture")]
    public string ReachabilityPosture { get; init; } = string.Empty;
}

/// <summary>Platform SLO posture and replica-local retained-tail diagnostic.</summary>
public sealed record OperateSloStatus
{
    /// <summary>Whether a platform availability SLO source is configured.</summary>
    [JsonPropertyName("configured")]
    public bool Configured { get; init; }

    /// <summary>Reason explaining why platform SLO evaluation is unavailable, if any.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }

    /// <summary>Platform availability evaluation when configured; null when unconfigured.</summary>
    [JsonPropertyName("availability")]
    public OperateSloAvailability? Availability { get; init; }

    /// <summary>Replica-local retained-tail diagnostic separate from platform SLI evaluation.</summary>
    [JsonPropertyName("nodeLocalRetainedTail")]
    public OperateNodeLocalRetainedTail NodeLocalRetainedTail { get; init; } = new();
}

/// <summary>Platform availability SLO evaluation figures.</summary>
public sealed record OperateSloAvailability
{
    /// <summary>Configured availability target ratio.</summary>
    [JsonPropertyName("target")]
    public double Target { get; init; }

    /// <summary>Evaluation window duration in seconds.</summary>
    [JsonPropertyName("windowSeconds")]
    public double WindowSeconds { get; init; }

    /// <summary>Total request count in the evaluation window.</summary>
    [JsonPropertyName("requestCount")]
    public long RequestCount { get; init; }

    /// <summary>Total error count in the evaluation window.</summary>
    [JsonPropertyName("errorCount")]
    public long ErrorCount { get; init; }

    /// <summary>Observed availability ratio, when requests were recorded.</summary>
    [JsonPropertyName("observed")]
    public double? Observed { get; init; }

    /// <summary>Error budget burn rate, when computable.</summary>
    [JsonPropertyName("burnRate")]
    public double? BurnRate { get; init; }

    /// <summary>Remaining error budget ratio, when computable.</summary>
    [JsonPropertyName("errorBudgetRemaining")]
    public double? ErrorBudgetRemaining { get; init; }

    /// <summary>Source that produced this platform availability evaluation.</summary>
    [JsonPropertyName("evaluationSource")]
    public string EvaluationSource { get; init; } = string.Empty;
}

/// <summary>Replica-local in-memory request tail diagnostic.</summary>
public sealed record OperateNodeLocalRetainedTail
{
    /// <summary>Scope identifier describing the local diagnostic boundary.</summary>
    [JsonPropertyName("scope")]
    public string Scope { get; init; } = string.Empty;

    /// <summary>Indicates whether this retained tail represents a platform SLI (always false).</summary>
    [JsonPropertyName("isPlatformSli")]
    public bool IsPlatformSli { get; init; }

    /// <summary>Configured availability target ratio, if any.</summary>
    [JsonPropertyName("configuredTarget")]
    public double? ConfiguredTarget { get; init; }

    /// <summary>Configured SLO window duration in seconds.</summary>
    [JsonPropertyName("configuredWindowSeconds")]
    public int ConfiguredWindowSeconds { get; init; }

    /// <summary>Observed retention window span in seconds.</summary>
    [JsonPropertyName("retentionWindowSeconds")]
    public double RetentionWindowSeconds { get; init; }

    /// <summary>Age in seconds of the oldest retained sample.</summary>
    [JsonPropertyName("oldestRetainedSampleAgeSeconds")]
    public double? OldestRetainedSampleAgeSeconds { get; init; }

    /// <summary>Age in seconds of the newest retained sample.</summary>
    [JsonPropertyName("newestRetainedSampleAgeSeconds")]
    public double? NewestRetainedSampleAgeSeconds { get; init; }

    /// <summary>Number of requests currently retained in the replica buffer.</summary>
    [JsonPropertyName("retainedRequestCount")]
    public long RetainedRequestCount { get; init; }

    /// <summary>Number of retained HTTP 5xx server error responses.</summary>
    [JsonPropertyName("retainedHttpServerErrorCount")]
    public long RetainedHttpServerErrorCount { get; init; }

    /// <summary>Retained non-5xx ratio across buffered HTTP requests.</summary>
    [JsonPropertyName("retainedHttpSuccessRatio")]
    public double? RetainedHttpSuccessRatio { get; init; }

    /// <summary>Total samples recorded by the replica since process start or reset.</summary>
    [JsonPropertyName("totalRecordedSinceReset")]
    public long TotalRecordedSinceReset { get; init; }

    /// <summary>Count of samples overwritten due to ring-buffer capacity.</summary>
    [JsonPropertyName("overwrittenSampleCount")]
    public long OverwrittenSampleCount { get; init; }

    /// <summary>Whether in-band protocol errors are included in the retained error count.</summary>
    [JsonPropertyName("includesInBandErrors")]
    public bool IncludesInBandErrors { get; init; }

    /// <summary>Description of how buffer counters reset on restart.</summary>
    [JsonPropertyName("resetBehavior")]
    public string ResetBehavior { get; init; } = string.Empty;

    /// <summary>Authoritative endpoint backing this diagnostic.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Per-protocol retained-tail diagnostics.</summary>
    [JsonPropertyName("protocols")]
    public IReadOnlyList<OperateNodeLocalProtocolTail> Protocols { get; init; } = [];
}

/// <summary>Per-protocol buffer retention metrics within a replica-local retained tail.</summary>
public sealed record OperateNodeLocalProtocolTail
{
    /// <summary>Protocol name.</summary>
    [JsonPropertyName("protocol")]
    public string Protocol { get; init; } = string.Empty;

    /// <summary>Retained request count for this protocol.</summary>
    [JsonPropertyName("retainedRequestCount")]
    public long RetainedRequestCount { get; init; }

    /// <summary>Maximum ring-buffer capacity for this protocol.</summary>
    [JsonPropertyName("retentionCapacity")]
    public int RetentionCapacity { get; init; }

    /// <summary>Total samples recorded since reset for this protocol.</summary>
    [JsonPropertyName("totalRecordedSinceReset")]
    public long TotalRecordedSinceReset { get; init; }

    /// <summary>Count of samples overwritten for this protocol.</summary>
    [JsonPropertyName("overwrittenSampleCount")]
    public long OverwrittenSampleCount { get; init; }

    /// <summary>Age in seconds of the oldest retained sample for this protocol.</summary>
    [JsonPropertyName("oldestRetainedSampleAgeSeconds")]
    public double? OldestRetainedSampleAgeSeconds { get; init; }

    /// <summary>Age in seconds of the newest retained sample for this protocol.</summary>
    [JsonPropertyName("newestRetainedSampleAgeSeconds")]
    public double? NewestRetainedSampleAgeSeconds { get; init; }
}
