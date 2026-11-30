// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Operational control-plane client for operate status, ops health, findings, autonomy, proposals, and events.</summary>
public interface IHonuaAdminOpsClient
{
    /// <summary>Gets the server-authoritative aggregated operational status.</summary>
    Task<OperateStatusResponse> GetOperateStatusAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Gets the consolidated operational health snapshot.</summary>
    Task<OpsHealthSnapshotResponse> GetOpsHealthAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Gets historical operational health latency and vitals rollups.</summary>
    Task<OpsHealthHistoryResponse> GetOpsHealthHistoryAsync(
        OpsHealthHistoryQuery? query = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Lists active deterministic operational findings.</summary>
    Task<OpsFindingsListResponse> ListFindingsAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Gets a single active operational finding by identifier, or null when not active.</summary>
    Task<OpsFindingResponse?> GetFindingAsync(string findingId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Proposes or routes the recommended remediation action for an operational finding.</summary>
    Task<OpsFindingProposeResponse> ProposeFindingActionAsync(
        string findingId,
        OpsFindingProposeRequest? request = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Lists effective ops autonomy policies across all known finding rules.</summary>
    Task<OpsAutonomyPolicyListResponse> ListAutonomyPoliciesAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Gets the effective ops autonomy policy and track record for a finding rule.</summary>
    Task<OpsAutonomyPolicyResponse> GetAutonomyPolicyAsync(string rule, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Updates the ops autonomy policy for a finding rule.</summary>
    Task<OpsAutonomyPolicyResponse> PutAutonomyPolicyAsync(
        string rule,
        OpsAutonomyPolicyUpdateRequest request,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Gets global ops autonomy settings including the kill switch state.</summary>
    Task<OpsAutonomySettingsResponse> GetAutonomySettingsAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Updates global ops autonomy settings including the kill switch state.</summary>
    Task<OpsAutonomySettingsResponse> PutAutonomySettingsAsync(
        OpsAutonomySettingsUpdateRequest request,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Lists governed operation proposals matching optional filters.</summary>
    Task<OpsProposalListResponse> ListProposalsAsync(
        OpsProposalListQuery? query = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Gets the full detail view for a governed operation proposal.</summary>
    Task<OpsProposalDetailResponse> GetProposalAsync(string proposalId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Opens a human approval review and retrieves a transient approval capability grant.</summary>
    Task<OpsProposalHumanReviewResponse> GetProposalApprovalReviewAsync(
        string proposalId,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Approves a governed operation proposal using an optional approval capability token.</summary>
    Task<OpsProposalDetailResponse> ApproveProposalAsync(
        string proposalId,
        string? approvalCapability = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Rejects a governed operation proposal with an operator-supplied reason.</summary>
    Task<OpsProposalDetailResponse> RejectProposalAsync(
        string proposalId,
        OpsProposalRejectRequest request,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");

    /// <summary>Lists operational timeline events matching optional query filters.</summary>
    Task<OperateEventPageResponse> ListOperateEventsAsync(
        OperateEventQuery? query = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for Ops operations.");
}
