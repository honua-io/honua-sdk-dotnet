// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Evidence freshness and completeness posture reported alongside operational responses.</summary>
public sealed record OpsEvidencePosture
{
    /// <summary>Schema version of the evidence posture envelope.</summary>
    [JsonPropertyName("schemaVersion")]
    public string SchemaVersion { get; init; } = "1.0";

    /// <summary>Overall evidence posture status.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Per-source evidence envelopes contributing to this response.</summary>
    [JsonPropertyName("sources")]
    public IReadOnlyList<OpsEvidenceSourceEnvelope> Sources { get; init; } = [];
}

/// <summary>Freshness, backend identity, and completeness metadata for a single evidence source.</summary>
public sealed record OpsEvidenceSourceEnvelope
{
    /// <summary>Canonical identifier of the evidence source.</summary>
    [JsonPropertyName("sourceId")]
    public string SourceId { get; init; } = string.Empty;

    /// <summary>Backing store classification for the source.</summary>
    [JsonPropertyName("backendKind")]
    public string BackendKind { get; init; } = string.Empty;

    /// <summary>Optional backing component identifier.</summary>
    [JsonPropertyName("backendId")]
    public string? BackendId { get; init; }

    /// <summary>Timestamp when the underlying source was last observed.</summary>
    [JsonPropertyName("observedAt")]
    public DateTimeOffset? ObservedAt { get; init; }

    /// <summary>Timestamp of the most recent successful read from the source.</summary>
    [JsonPropertyName("lastSuccessfulAt")]
    public DateTimeOffset? LastSuccessfulAt { get; init; }

    /// <summary>Completeness classification for the source.</summary>
    [JsonPropertyName("completeness")]
    public string Completeness { get; init; } = string.Empty;

    /// <summary>Machine-readable reason codes explaining degraded or partial evidence.</summary>
    [JsonPropertyName("reasonCodes")]
    public IReadOnlyList<string> ReasonCodes { get; init; } = [];

    /// <summary>Optional time-window, pagination, and replica coverage metadata.</summary>
    [JsonPropertyName("coverage")]
    public OpsEvidenceSourceCoverage? Coverage { get; init; }

    /// <summary>Maximum permitted observation age in seconds.</summary>
    [JsonPropertyName("maximumAgeSeconds")]
    public long? MaximumAgeSeconds { get; init; }

    /// <summary>Timestamp after which this observation is considered stale.</summary>
    [JsonPropertyName("validUntil")]
    public DateTimeOffset? ValidUntil { get; init; }
}

/// <summary>Window, page, replica, and component coverage metadata for an evidence source.</summary>
public sealed record OpsEvidenceSourceCoverage
{
    /// <summary>Start of the requested time window.</summary>
    [JsonPropertyName("requestedFrom")]
    public DateTimeOffset? RequestedFrom { get; init; }

    /// <summary>End of the requested time window.</summary>
    [JsonPropertyName("requestedTo")]
    public DateTimeOffset? RequestedTo { get; init; }

    /// <summary>Earliest observation timestamp present in the returned data.</summary>
    [JsonPropertyName("returnedFrom")]
    public DateTimeOffset? ReturnedFrom { get; init; }

    /// <summary>Latest observation timestamp present in the returned data.</summary>
    [JsonPropertyName("returnedTo")]
    public DateTimeOffset? ReturnedTo { get; init; }

    /// <summary>One-based page number when paginated.</summary>
    [JsonPropertyName("page")]
    public int? Page { get; init; }

    /// <summary>Requested page size when paginated.</summary>
    [JsonPropertyName("pageSize")]
    public int? PageSize { get; init; }

    /// <summary>Whether additional pages exist beyond this response.</summary>
    [JsonPropertyName("hasMore")]
    public bool? HasMore { get; init; }

    /// <summary>Whether the returned result was truncated by a server cap.</summary>
    [JsonPropertyName("truncated")]
    public bool? Truncated { get; init; }

    /// <summary>Number of replicas observed in the sample.</summary>
    [JsonPropertyName("observedReplicaCount")]
    public int? ObservedReplicaCount { get; init; }

    /// <summary>Number of replicas expected for complete coverage.</summary>
    [JsonPropertyName("expectedReplicaCount")]
    public int? ExpectedReplicaCount { get; init; }

    /// <summary>Component identifiers included in the observation.</summary>
    [JsonPropertyName("includedComponentIds")]
    public IReadOnlyList<string>? IncludedComponentIds { get; init; }

    /// <summary>Component identifiers expected for full coverage.</summary>
    [JsonPropertyName("expectedComponentIds")]
    public IReadOnlyList<string>? ExpectedComponentIds { get; init; }
}

/// <summary>Server-authoritative aggregated operational status returned by the operate status endpoint.</summary>
public sealed record OperateStatusResponse
{
    /// <summary>Schema version of the operate status payload.</summary>
    [JsonPropertyName("schemaVersion")]
    public string SchemaVersion { get; init; } = string.Empty;

    /// <summary>Timestamp when the server generated the status response.</summary>
    [JsonPropertyName("generatedAt")]
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Overall operational verdict such as healthy, degraded, or unhealthy.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Human-readable reasons contributing to a non-healthy verdict.</summary>
    [JsonPropertyName("reasons")]
    public IReadOnlyList<string> Reasons { get; init; } = [];

    /// <summary>Per-domain operational rollups.</summary>
    [JsonPropertyName("domains")]
    public OperateStatusDomains Domains { get; init; } = new();

    /// <summary>Platform SLO posture and replica-local retained-tail diagnostic.</summary>
    [JsonPropertyName("slo")]
    public OperateSloStatus Slo { get; init; } = new();
}

/// <summary>Per-domain operational rollups inside an operate status response.</summary>
public sealed record OperateStatusDomains
{
    /// <summary>Deployment lifecycle summary.</summary>
    [JsonPropertyName("deploys")]
    public OperateDeploysStatus Deploys { get; init; } = new();

    /// <summary>Geoprocessing and background job summary.</summary>
    [JsonPropertyName("jobs")]
    public OperateJobsStatus Jobs { get; init; } = new();

    /// <summary>Alert dispatch and circuit-breaker summary.</summary>
    [JsonPropertyName("alerts")]
    public OperateAlertsStatus Alerts { get; init; } = new();

    /// <summary>Database migration readiness summary.</summary>
    [JsonPropertyName("migrations")]
    public OperateMigrationsStatus Migrations { get; init; } = new();

    /// <summary>Active deterministic operational findings summary.</summary>
    [JsonPropertyName("findings")]
    public OperateFindingsStatus Findings { get; init; } = new();

    /// <summary>Configured external telemetry backend summary.</summary>
    [JsonPropertyName("telemetryBackends")]
    public OperateTelemetryBackendsStatus TelemetryBackends { get; init; } = new();
}

/// <summary>Deployment domain rollup in an operate status response.</summary>
public sealed record OperateDeploysStatus
{
    /// <summary>Authoritative endpoint backing this rollup.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Whether deploy state could be read.</summary>
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    /// <summary>Count of active deploy operations.</summary>
    [JsonPropertyName("active")]
    public int Active { get; init; }

    /// <summary>Count of parked deploy operations.</summary>
    [JsonPropertyName("parked")]
    public int Parked { get; init; }

    /// <summary>Count of deploy operations awaiting human approval.</summary>
    [JsonPropertyName("awaitingApproval")]
    public int AwaitingApproval { get; init; }

    /// <summary>Counts keyed by deploy operation status.</summary>
    [JsonPropertyName("byStatus")]
    public IReadOnlyDictionary<string, int> ByStatus { get; init; } = new Dictionary<string, int>();

    /// <summary>Most recent terminal deploy outcome, if any.</summary>
    [JsonPropertyName("lastOutcome")]
    public string? LastOutcome { get; init; }
}

/// <summary>Job queue domain rollup in an operate status response.</summary>
public sealed record OperateJobsStatus
{
    /// <summary>Authoritative endpoint backing this rollup.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Whether job queue state could be read.</summary>
    [JsonPropertyName("available")]
    public bool Available { get; init; }

    /// <summary>Total active non-terminal jobs.</summary>
    [JsonPropertyName("totalActive")]
    public int TotalActive { get; init; }

    /// <summary>Count of queued jobs.</summary>
    [JsonPropertyName("queued")]
    public int Queued { get; init; }

    /// <summary>Count of running jobs.</summary>
    [JsonPropertyName("running")]
    public int Running { get; init; }

    /// <summary>Active execution backend identifiers.</summary>
    [JsonPropertyName("backends")]
    public IReadOnlyList<string> Backends { get; init; } = [];

    /// <summary>Job counts grouped by status and backend.</summary>
    [JsonPropertyName("byStatusBackend")]
    public IReadOnlyList<OperateJobBucket> ByStatusBackend { get; init; } = [];

    /// <summary>Execution substrate compatibility summary.</summary>
    [JsonPropertyName("substrate")]
    public OperateSubstrateStatus Substrate { get; init; } = new();
}

/// <summary>Job count bucket grouped by status and backend.</summary>
public sealed record OperateJobBucket
{
    /// <summary>Non-terminal job status.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Execution backend name.</summary>
    [JsonPropertyName("backend")]
    public string Backend { get; init; } = string.Empty;

    /// <summary>Number of jobs in this bucket.</summary>
    [JsonPropertyName("count")]
    public int Count { get; init; }
}

/// <summary>Execution substrate compatibility status.</summary>
public sealed record OperateSubstrateStatus
{
    /// <summary>Whether substrate compatibility was evaluated.</summary>
    [JsonPropertyName("evaluated")]
    public bool Evaluated { get; init; }

    /// <summary>Evaluated substrate profile identifier, if any.</summary>
    [JsonPropertyName("profile")]
    public string? Profile { get; init; }

    /// <summary>Whether the substrate is compatible, when evaluated.</summary>
    [JsonPropertyName("compatible")]
    public bool? Compatible { get; init; }

    /// <summary>Optional operator note describing the evaluation result.</summary>
    [JsonPropertyName("note")]
    public string? Note { get; init; }
}

/// <summary>Alert dispatch domain rollup in an operate status response.</summary>
public sealed record OperateAlertsStatus
{
    /// <summary>Authoritative endpoint backing this rollup.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Whether alert dispatching is enabled.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    /// <summary>Whether the background alert dispatcher is currently running.</summary>
    [JsonPropertyName("dispatcherRunning")]
    public bool DispatcherRunning { get; init; }

    /// <summary>Whether the most recent alert backlog poll failed.</summary>
    [JsonPropertyName("storagePollFailing")]
    public bool StoragePollFailing { get; init; }

    /// <summary>Count of open pending alert items, when available.</summary>
    [JsonPropertyName("open")]
    public long? Open { get; init; }

    /// <summary>Count of dead-lettered alert items, when available.</summary>
    [JsonPropertyName("deadLettered")]
    public long? DeadLettered { get; init; }

    /// <summary>Timestamp of the most recent alert backlog poll.</summary>
    [JsonPropertyName("lastPollAt")]
    public DateTimeOffset? LastPollAt { get; init; }

    /// <summary>Circuit-breaker state per alert delivery channel.</summary>
    [JsonPropertyName("channelCircuits")]
    public IReadOnlyList<OperateChannelCircuit> ChannelCircuits { get; init; } = [];
}

/// <summary>Circuit-breaker state for a single alert delivery channel.</summary>
public sealed record OperateChannelCircuit
{
    /// <summary>Alert delivery channel name.</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = string.Empty;

    /// <summary>Current circuit-breaker state.</summary>
    [JsonPropertyName("state")]
    public string State { get; init; } = string.Empty;
}

/// <summary>Database migration rollup in an operate status response.</summary>
public sealed record OperateMigrationsStatus
{
    /// <summary>Authoritative endpoint backing this rollup.</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Count of pending migration scripts.</summary>
    [JsonPropertyName("pending")]
    public int Pending { get; init; }

    /// <summary>Count of pending contract-phase migration scripts.</summary>
    [JsonPropertyName("pendingContract")]
    public int PendingContract { get; init; }

    /// <summary>Whether a database upgrade is required.</summary>
    [JsonPropertyName("upgradeRequired")]
    public bool UpgradeRequired { get; init; }

    /// <summary>Overall migration classification.</summary>
    [JsonPropertyName("classification")]
    public string Classification { get; init; } = string.Empty;
}
