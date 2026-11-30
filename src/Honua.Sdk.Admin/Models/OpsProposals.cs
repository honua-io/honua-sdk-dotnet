// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Optional query filters when listing governed operation proposals.</summary>
public sealed record OpsProposalListQuery
{
    /// <summary>Optional proposal status filter.</summary>
    public string? Status { get; init; }

    /// <summary>Optional operation kind filter.</summary>
    public string? Kind { get; init; }

    /// <summary>Optional requester actor identifier filter.</summary>
    public string? RequestedBy { get; init; }
}

/// <summary>List of governed operation proposal summaries.</summary>
public sealed record OpsProposalListResponse
{
    /// <summary>Matching proposal summaries.</summary>
    [JsonPropertyName("proposals")]
    public IReadOnlyList<OpsProposalSummary> Proposals { get; init; } = [];
}

/// <summary>Summary metadata for a governed operation proposal.</summary>
public sealed record OpsProposalSummary
{
    /// <summary>Stable proposal identifier.</summary>
    [JsonPropertyName("proposalId")]
    public string ProposalId { get; init; } = string.Empty;

    /// <summary>Operation class kind.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>Current proposal lifecycle status.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Actor who initiated the proposal.</summary>
    [JsonPropertyName("requestedBy")]
    public string? RequestedBy { get; init; }

    /// <summary>Agent identity that initiated the proposal, if any.</summary>
    [JsonPropertyName("requestedByAgent")]
    public string? RequestedByAgent { get; init; }

    /// <summary>Originating finding identifier, if created from an ops finding.</summary>
    [JsonPropertyName("findingId")]
    public string? FindingId { get; init; }

    /// <summary>Autonomy rule identifier, if created from an ops finding.</summary>
    [JsonPropertyName("autonomyRule")]
    public string? AutonomyRule { get; init; }

    /// <summary>Typed action discriminator for the proposed operation.</summary>
    [JsonPropertyName("actionDiscriminator")]
    public string? ActionDiscriminator { get; init; }

    /// <summary>Human-readable summary of the proposed change.</summary>
    [JsonPropertyName("summary")]
    public string Summary { get; init; } = string.Empty;

    /// <summary>Risk classification assigned by the server.</summary>
    [JsonPropertyName("riskLevel")]
    public string RiskLevel { get; init; } = string.Empty;

    /// <summary>Timestamp when the proposal was created.</summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Timestamp when the proposal was last updated.</summary>
    [JsonPropertyName("updatedAt")]
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>Full detail view for a governed operation proposal.</summary>
public sealed record OpsProposalDetailResponse
{
    /// <summary>Stable proposal identifier.</summary>
    [JsonPropertyName("proposalId")]
    public string ProposalId { get; init; } = string.Empty;

    /// <summary>Canonical operation catalog identifier.</summary>
    [JsonPropertyName("operationId")]
    public string? OperationId { get; init; }

    /// <summary>Optimistic concurrency version of the proposal.</summary>
    [JsonPropertyName("version")]
    public long Version { get; init; }

    /// <summary>Hash of the sealed execution plan.</summary>
    [JsonPropertyName("planHash")]
    public string? PlanHash { get; init; }

    /// <summary>Sealed plan hash field emitted by earlier server revisions.</summary>
    [JsonPropertyName("sealedPlanHash")]
    public string? SealedPlanHash { get; init; }

    /// <summary>Initiation source classification.</summary>
    [JsonPropertyName("initiation")]
    public string Initiation { get; init; } = string.Empty;

    /// <summary>Approval channel used to resolve the proposal, if resolved.</summary>
    [JsonPropertyName("approvalChannel")]
    public string? ApprovalChannel { get; init; }

    /// <summary>Whether the underlying catalog or plan state moved and requires reproposal.</summary>
    [JsonPropertyName("requiresReproposal")]
    public bool RequiresReproposal { get; init; }

    /// <summary>Operator guidance when reproposal or remediation is required.</summary>
    [JsonPropertyName("approvalRemediation")]
    public string? ApprovalRemediation { get; init; }

    /// <summary>Operation class kind.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>Current proposal or execution lifecycle status.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Actor who initiated the proposal.</summary>
    [JsonPropertyName("requestedBy")]
    public string? RequestedBy { get; init; }

    /// <summary>Agent identity that initiated the proposal, if any.</summary>
    [JsonPropertyName("requestedByAgent")]
    public string? RequestedByAgent { get; init; }

    /// <summary>Originating finding identifier, if created from an ops finding.</summary>
    [JsonPropertyName("findingId")]
    public string? FindingId { get; init; }

    /// <summary>Autonomy rule identifier, if created from an ops finding.</summary>
    [JsonPropertyName("autonomyRule")]
    public string? AutonomyRule { get; init; }

    /// <summary>Typed action discriminator for the proposed operation.</summary>
    [JsonPropertyName("actionDiscriminator")]
    public string? ActionDiscriminator { get; init; }

    /// <summary>Human-readable summary of the proposed change.</summary>
    [JsonPropertyName("summary")]
    public string Summary { get; init; } = string.Empty;

    /// <summary>Planned change diff lines.</summary>
    [JsonPropertyName("diff")]
    public IReadOnlyList<string> Diff { get; init; } = [];

    /// <summary>Dry-run preview lines.</summary>
    [JsonPropertyName("dryRun")]
    public IReadOnlyList<string> DryRun { get; init; } = [];

    /// <summary>Redacted execution payload returned as a JSON string or element.</summary>
    [JsonPropertyName("executionPayload")]
    public JsonElement? ExecutionPayload { get; init; }

    /// <summary>Risk classification assigned by the server.</summary>
    [JsonPropertyName("riskLevel")]
    public string RiskLevel { get; init; } = string.Empty;

    /// <summary>Blocking reasons preventing approval or execution.</summary>
    [JsonPropertyName("blockingReasons")]
    public IReadOnlyList<string> BlockingReasons { get; init; } = [];

    /// <summary>Non-blocking operator warnings.</summary>
    [JsonPropertyName("warnings")]
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Guardrail tier evaluated for this proposal.</summary>
    [JsonPropertyName("guardrailTier")]
    public string? GuardrailTier { get; init; }

    /// <summary>Actor who approved or rejected the proposal.</summary>
    [JsonPropertyName("resolvedBy")]
    public string? ResolvedBy { get; init; }

    /// <summary>Reason recorded when resolving the proposal.</summary>
    [JsonPropertyName("resolutionReason")]
    public string? ResolutionReason { get; init; }

    /// <summary>Execution operation identifier created upon approval.</summary>
    [JsonPropertyName("executionOperationId")]
    public string? ExecutionOperationId { get; init; }

    /// <summary>Timestamp when the proposal was created.</summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Timestamp when the proposal was last updated.</summary>
    [JsonPropertyName("updatedAt")]
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>Timestamp when the proposal was resolved.</summary>
    [JsonPropertyName("resolvedAt")]
    public DateTimeOffset? ResolvedAt { get; init; }
}

/// <summary>Human approval review response containing the reviewed proposal and transient capability grant.</summary>
public sealed record OpsProposalHumanReviewResponse
{
    /// <summary>Proposal detail snapshot bound to this review.</summary>
    [JsonPropertyName("proposal")]
    public OpsProposalDetailResponse Proposal { get; init; } = new();

    /// <summary>Transient approval review grant carrying the short-lived capability.</summary>
    [JsonPropertyName("review")]
    public OpsProposalHumanReviewGrant Review { get; init; } = new();
}

/// <summary>Short-lived human approval grant returned by the proposal approval-review endpoint.</summary>
public sealed record OpsProposalHumanReviewGrant
{
    /// <summary>Optional server scope identifier bound to the review grant.</summary>
    [JsonPropertyName("tenantId")]
    public string? ScopeId { get; init; }

    /// <summary>Proposal identifier bound to this grant.</summary>
    [JsonPropertyName("proposalId")]
    public string ProposalId { get; init; } = string.Empty;

    /// <summary>Proposal version bound to this grant.</summary>
    [JsonPropertyName("proposalVersion")]
    public long ProposalVersion { get; init; }

    /// <summary>Sealed plan hash bound to this grant.</summary>
    [JsonPropertyName("planHash")]
    public string PlanHash { get; init; } = string.Empty;

    /// <summary>UTC expiration timestamp of the capability token.</summary>
    [JsonPropertyName("expiresAt")]
    public DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Transient opaque approval capability to pass on approve; never persist or log.</summary>
    [JsonPropertyName("capability")]
    public string Capability { get; init; } = string.Empty;
}

/// <summary>Request payload to reject a governed operation proposal.</summary>
public sealed record OpsProposalRejectRequest
{
    /// <summary>Required operator reason explaining why the proposal was rejected.</summary>
    [JsonPropertyName("reason")]
    public required string Reason { get; init; }
}
