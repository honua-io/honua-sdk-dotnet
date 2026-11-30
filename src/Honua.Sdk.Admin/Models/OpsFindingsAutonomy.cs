// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>List of active deterministic operational findings.</summary>
public sealed record OpsFindingsListResponse
{
    /// <summary>Evidence freshness and completeness posture for the findings evaluation.</summary>
    [JsonPropertyName("evidencePosture")]
    public OpsEvidencePosture? EvidencePosture { get; init; }

    /// <summary>Timestamp when the findings list was evaluated.</summary>
    [JsonPropertyName("generatedAt")]
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Active operational findings.</summary>
    [JsonPropertyName("findings")]
    public IReadOnlyList<OpsFindingResponse> Findings { get; init; } = [];
}

/// <summary>Deterministic operational finding with bounded evidence references and optional recommended action.</summary>
public sealed record OpsFindingResponse
{
    /// <summary>Evidence source identifiers required to evaluate this finding.</summary>
    [JsonPropertyName("requiredSourceIds")]
    public IReadOnlyList<string> RequiredSourceIds { get; init; } = [];

    /// <summary>Observation window coverage for this finding, when available.</summary>
    [JsonPropertyName("observationWindow")]
    public OpsEvidenceSourceCoverage? ObservationWindow { get; init; }

    /// <summary>Stable finding identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Rule identifier that produced the finding.</summary>
    [JsonPropertyName("rule")]
    public string Rule { get; init; } = string.Empty;

    /// <summary>Severity level such as Info, Warning, or Critical.</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    /// <summary>Short operator-facing finding title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Plain-language explanation of the detected condition.</summary>
    [JsonPropertyName("explanation")]
    public string Explanation { get; init; } = string.Empty;

    /// <summary>Timestamp when the condition was detected.</summary>
    [JsonPropertyName("detectedAt")]
    public DateTimeOffset DetectedAt { get; init; }

    /// <summary>Structured subject identifiers associated with the finding.</summary>
    [JsonPropertyName("subject")]
    public OpsFindingSubject? Subject { get; init; }

    /// <summary>Bounded evidence references supporting this finding.</summary>
    [JsonPropertyName("evidenceRefs")]
    public IReadOnlyList<string> EvidenceRefs { get; init; } = [];

    /// <summary>Recommended remediation action, or null when informational only.</summary>
    [JsonPropertyName("recommendedAction")]
    public OpsFindingAction? RecommendedAction { get; init; }
}

/// <summary>Subject identifiers describing what resource a finding applies to.</summary>
public sealed record OpsFindingSubject
{
    /// <summary>Deployment target identifier, if applicable.</summary>
    [JsonPropertyName("targetId")]
    public string? TargetId { get; init; }

    /// <summary>Workload identifier, if applicable.</summary>
    [JsonPropertyName("workloadId")]
    public string? WorkloadId { get; init; }

    /// <summary>Alert delivery channel name, if applicable.</summary>
    [JsonPropertyName("channel")]
    public string? Channel { get; init; }

    /// <summary>Operation identifier, if applicable.</summary>
    [JsonPropertyName("operationId")]
    public string? OperationId { get; init; }

    /// <summary>Platform release version, if applicable.</summary>
    [JsonPropertyName("releaseVersion")]
    public string? ReleaseVersion { get; init; }

    /// <summary>Serving protocol name, if applicable.</summary>
    [JsonPropertyName("protocol")]
    public string? Protocol { get; init; }
}

/// <summary>Recommended remediation action attached to an operational finding.</summary>
public sealed record OpsFindingAction
{
    /// <summary>Action kind discriminator.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>Short summary of the recommended action.</summary>
    [JsonPropertyName("summary")]
    public string Summary { get; init; } = string.Empty;

    /// <summary>Explanation of why this action is recommended.</summary>
    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;

    /// <summary>Whether the action is eligible for auto-apply under graduated autonomy.</summary>
    [JsonPropertyName("autoSafe")]
    public bool AutoSafe { get; init; }

    /// <summary>Estimated blast radius count for guardrail evaluation.</summary>
    [JsonPropertyName("blastRadius")]
    public int BlastRadius { get; init; } = 1;
}

/// <summary>Optional request body when proposing an operational finding's recommended action.</summary>
public sealed record OpsFindingProposeRequest
{
    /// <summary>Optional root provisioning operation identifier to correlate with the proposal.</summary>
    [JsonPropertyName("rootProvisioningOperationId")]
    public string? RootProvisioningOperationId { get; init; }
}

/// <summary>Outcome of proposing a finding's recommended action.</summary>
public sealed record OpsFindingProposeResponse
{
    /// <summary>Finding identifier that was proposed.</summary>
    [JsonPropertyName("findingId")]
    public string FindingId { get; init; } = string.Empty;

    /// <summary>Outcome status such as ProposalCreated, Executed, Blocked, or NotSupported.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Created proposal identifier, when a proposal was opened.</summary>
    [JsonPropertyName("proposalId")]
    public string? ProposalId { get; init; }

    /// <summary>Execution operation identifier, when execution started.</summary>
    [JsonPropertyName("executionOperationId")]
    public string? ExecutionOperationId { get; init; }

    /// <summary>Operator-facing outcome message.</summary>
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    /// <summary>Normalized root provisioning operation identifier, when supplied.</summary>
    [JsonPropertyName("rootProvisioningOperationId")]
    public string? RootProvisioningOperationId { get; init; }
}

/// <summary>List of effective ops autonomy policies across all known rules.</summary>
public sealed record OpsAutonomyPolicyListResponse
{
    /// <summary>Timestamp when the policy list was generated.</summary>
    [JsonPropertyName("generatedAt")]
    public DateTimeOffset GeneratedAt { get; init; }

    /// <summary>Effective autonomy policies ordered by rule name.</summary>
    [JsonPropertyName("policies")]
    public IReadOnlyList<OpsAutonomyPolicyResponse> Policies { get; init; } = [];
}

/// <summary>Effective autonomy policy and historical track record for a single finding rule.</summary>
public sealed record OpsAutonomyPolicyResponse
{
    /// <summary>Finding rule identifier.</summary>
    [JsonPropertyName("rule")]
    public string Rule { get; init; } = string.Empty;

    /// <summary>Whether an explicit persisted override exists rather than an effective default.</summary>
    [JsonPropertyName("isPersisted")]
    public bool? IsPersisted { get; init; }

    /// <summary>Autonomy mode such as ProposeOnly or AutoApply.</summary>
    [JsonPropertyName("mode")]
    public string Mode { get; init; } = string.Empty;

    /// <summary>Maximum automatic actions permitted per rolling window.</summary>
    [JsonPropertyName("maxAutoActionsPerWindow")]
    public int MaxAutoActionsPerWindow { get; init; }

    /// <summary>Rolling rate-limit window duration in seconds.</summary>
    [JsonPropertyName("windowSeconds")]
    public int WindowSeconds { get; init; }

    /// <summary>Maximum blast radius eligible for automatic execution.</summary>
    [JsonPropertyName("maxBlastRadius")]
    public int MaxBlastRadius { get; init; }

    /// <summary>Timestamp when the policy was last updated.</summary>
    [JsonPropertyName("updatedAt")]
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Actor who last updated the policy.</summary>
    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; init; }

    /// <summary>Historical proposal and auto-apply outcomes for this rule.</summary>
    [JsonPropertyName("trackRecord")]
    public OpsAutonomyTrackRecord TrackRecord { get; init; } = new();

    /// <summary>Prior mode before an update, when returned by the server.</summary>
    [JsonPropertyName("previousMode")]
    public string? PreviousMode { get; init; }

    /// <summary>Audit entry identifier recording the policy change, when returned.</summary>
    [JsonPropertyName("auditEntryId")]
    public string? AuditEntryId { get; init; }

    /// <summary>Hash of the audit entry recording the policy change, when returned.</summary>
    [JsonPropertyName("auditEntryHash")]
    public string? AuditEntryHash { get; init; }

    /// <summary>Whether the audit chain verified cleanly, when returned.</summary>
    [JsonPropertyName("auditChainVerified")]
    public bool? AuditChainVerified { get; init; }
}

/// <summary>Historical proposal and automated action counters for an autonomy rule.</summary>
public sealed record OpsAutonomyTrackRecord
{
    /// <summary>Count of proposals raised for this rule.</summary>
    [JsonPropertyName("proposalsRaised")]
    public long ProposalsRaised { get; init; }

    /// <summary>Count of proposals approved for this rule.</summary>
    [JsonPropertyName("proposalsApproved")]
    public long ProposalsApproved { get; init; }

    /// <summary>Count of proposals rejected for this rule.</summary>
    [JsonPropertyName("proposalsRejected")]
    public long ProposalsRejected { get; init; }

    /// <summary>Count of automatically applied actions for this rule.</summary>
    [JsonPropertyName("autoApplied")]
    public long AutoApplied { get; init; }

    /// <summary>Count of rolled-back actions for this rule.</summary>
    [JsonPropertyName("rolledBack")]
    public long RolledBack { get; init; }

    /// <summary>Count of failed actions for this rule.</summary>
    [JsonPropertyName("failed")]
    public long Failed { get; init; }

    /// <summary>Timestamp of the earliest recorded activity for this rule.</summary>
    [JsonPropertyName("firstActivityAt")]
    public DateTimeOffset? FirstActivityAt { get; init; }

    /// <summary>Timestamp of the most recent recorded activity for this rule.</summary>
    [JsonPropertyName("lastActivityAt")]
    public DateTimeOffset? LastActivityAt { get; init; }
}

/// <summary>Request payload to update an autonomy policy for a finding rule.</summary>
public sealed record OpsAutonomyPolicyUpdateRequest
{
    /// <summary>Target autonomy mode such as ProposeOnly or AutoApply.</summary>
    [JsonPropertyName("mode")]
    public string? Mode { get; init; }

    /// <summary>Optional maximum automatic actions permitted per window.</summary>
    [JsonPropertyName("maxAutoActionsPerWindow")]
    public int? MaxAutoActionsPerWindow { get; init; }

    /// <summary>Optional rolling window duration in seconds.</summary>
    [JsonPropertyName("windowSeconds")]
    public int? WindowSeconds { get; init; }

    /// <summary>Optional maximum blast radius eligible for automatic execution.</summary>
    [JsonPropertyName("maxBlastRadius")]
    public int? MaxBlastRadius { get; init; }

    /// <summary>Operator reason recorded in the audit trail.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}

/// <summary>Global ops autonomy settings including the emergency kill switch.</summary>
public sealed record OpsAutonomySettingsResponse
{
    /// <summary>Whether the global kill switch is enabled, forcing all rules to propose-only.</summary>
    [JsonPropertyName("killSwitchEnabled")]
    public bool KillSwitchEnabled { get; init; }

    /// <summary>Timestamp when autonomy settings were last updated.</summary>
    [JsonPropertyName("updatedAt")]
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Actor who last updated autonomy settings.</summary>
    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; init; }
}

/// <summary>Request payload to update global ops autonomy settings.</summary>
public sealed record OpsAutonomySettingsUpdateRequest
{
    /// <summary>Target state for the global kill switch.</summary>
    [JsonPropertyName("killSwitchEnabled")]
    public required bool KillSwitchEnabled { get; init; }

    /// <summary>Optional operator reason recorded in the audit trail.</summary>
    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}
