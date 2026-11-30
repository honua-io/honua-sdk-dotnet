// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    private const string OperateStatusPath = "/api/v1/operate/status";
    private const string ApprovalCapabilityHeader = "X-Honua-Approval-Capability";

    /// <summary>Gets the server-authoritative aggregated operational status.</summary>
    public async Task<OperateStatusResponse> GetOperateStatusAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
            OperateStatusPath,
            HonuaAdminJsonContext.Default.OperateStatusResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no operate status.", "GetOperateStatus");

    /// <summary>Gets the consolidated operational health snapshot.</summary>
    public async Task<OpsHealthSnapshotResponse> GetOpsHealthAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/observability/ops-health",
            HonuaAdminJsonContext.Default.OpsHealthSnapshotResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no ops-health snapshot.", "GetOpsHealth");

    /// <summary>Gets historical operational health latency and vitals rollups.</summary>
    public async Task<OpsHealthHistoryResponse> GetOpsHealthHistoryAsync(
        OpsHealthHistoryQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var queryString = query is null
            ? string.Empty
            : BuildQuery(
                ("window", TrimOrNull(query.Window)),
                ("resolution", TrimOrNull(query.Resolution)),
                ("perReplica", query.PerReplica is { } perReplica ? (perReplica ? "true" : "false") : null));

        return await GetRawAsync(
            $"{ApiPrefix}/observability/ops-health/history{queryString}",
            HonuaAdminJsonContext.Default.OpsHealthHistoryResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no ops-health history.", "GetOpsHealthHistory");
    }

    /// <summary>Lists active deterministic operational findings.</summary>
    public async Task<OpsFindingsListResponse> ListFindingsAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/observability/findings",
            HonuaAdminJsonContext.Default.OpsFindingsListResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no ops findings.", "ListFindings");

    /// <summary>Gets a single active operational finding by identifier, or null when not active.</summary>
    public async Task<OpsFindingResponse?> GetFindingAsync(string findingId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(findingId);

        var trimmedId = findingId.Trim();
        var list = await ListFindingsAsync(cancellationToken).ConfigureAwait(false);
        return list.Findings.FirstOrDefault(finding => string.Equals(finding.Id, trimmedId, StringComparison.Ordinal));
    }

    /// <summary>Proposes or routes the recommended remediation action for an operational finding.</summary>
    public async Task<OpsFindingProposeResponse> ProposeFindingActionAsync(
        string findingId,
        OpsFindingProposeRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var path = $"{ApiPrefix}/observability/findings/{HonuaPathSegment.Escape(findingId, nameof(findingId))}/propose";
        var result = request is null
            ? await PostRawAsync(
                path,
                HonuaAdminJsonContext.Default.OpsFindingProposeResponse,
                cancellationToken).ConfigureAwait(false)
            : await PostRawAsync(
                path,
                request,
                HonuaAdminJsonContext.Default.OpsFindingProposeRequest,
                HonuaAdminJsonContext.Default.OpsFindingProposeResponse,
                cancellationToken).ConfigureAwait(false);

        return result ?? throw new HonuaAdminOperationException("Server returned no finding proposal response.", "ProposeFindingAction");
    }

    /// <summary>Lists effective ops autonomy policies across all known finding rules.</summary>
    public async Task<OpsAutonomyPolicyListResponse> ListAutonomyPoliciesAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/observability/autonomy/policies",
            HonuaAdminJsonContext.Default.OpsAutonomyPolicyListResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no autonomy policies.", "ListAutonomyPolicies");

    /// <summary>Gets the effective ops autonomy policy and track record for a finding rule.</summary>
    public async Task<OpsAutonomyPolicyResponse> GetAutonomyPolicyAsync(string rule, CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/observability/autonomy/policies/{HonuaPathSegment.Escape(rule, nameof(rule))}",
            HonuaAdminJsonContext.Default.OpsAutonomyPolicyResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no autonomy policy.", "GetAutonomyPolicy");

    /// <summary>Updates the ops autonomy policy for a finding rule.</summary>
    public async Task<OpsAutonomyPolicyResponse> PutAutonomyPolicyAsync(
        string rule,
        OpsAutonomyPolicyUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var path = $"{ApiPrefix}/observability/autonomy/policies/{HonuaPathSegment.Escape(rule, nameof(rule))}";
        using var message = new HttpRequestMessage(HttpMethod.Put, CreateRequestUri(path))
        {
            Content = JsonContent.Create(request, HonuaAdminJsonContext.Default.OpsAutonomyPolicyUpdateRequest)
        };

        return await SendRawJsonAsync(
            message,
            HonuaAdminJsonContext.Default.OpsAutonomyPolicyResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no updated autonomy policy.", "PutAutonomyPolicy");
    }

    /// <summary>Gets global ops autonomy settings including the kill switch state.</summary>
    public async Task<OpsAutonomySettingsResponse> GetAutonomySettingsAsync(CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/observability/autonomy/settings",
            HonuaAdminJsonContext.Default.OpsAutonomySettingsResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no autonomy settings.", "GetAutonomySettings");

    /// <summary>Updates global ops autonomy settings including the kill switch state.</summary>
    public async Task<OpsAutonomySettingsResponse> PutAutonomySettingsAsync(
        OpsAutonomySettingsUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Put, CreateRequestUri($"{ApiPrefix}/observability/autonomy/settings"))
        {
            Content = JsonContent.Create(request, HonuaAdminJsonContext.Default.OpsAutonomySettingsUpdateRequest)
        };

        return await SendRawJsonAsync(
            message,
            HonuaAdminJsonContext.Default.OpsAutonomySettingsResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no updated autonomy settings.", "PutAutonomySettings");
    }

    /// <summary>Lists governed operation proposals matching optional filters.</summary>
    public async Task<OpsProposalListResponse> ListProposalsAsync(
        OpsProposalListQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var queryString = query is null
            ? string.Empty
            : BuildQuery(
                ("status", TrimOrNull(query.Status)),
                ("kind", TrimOrNull(query.Kind)),
                ("requestedBy", TrimOrNull(query.RequestedBy)));

        return await GetRawAsync(
            $"{ApiPrefix}/proposals{queryString}",
            HonuaAdminJsonContext.Default.OpsProposalListResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no proposal list.", "ListProposals");
    }

    /// <summary>Gets the full detail view for a governed operation proposal.</summary>
    public async Task<OpsProposalDetailResponse> GetProposalAsync(string proposalId, CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/proposals/{HonuaPathSegment.Escape(proposalId, nameof(proposalId))}",
            HonuaAdminJsonContext.Default.OpsProposalDetailResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no proposal detail.", "GetProposal");

    /// <summary>Opens a human approval review and retrieves a transient approval capability grant.</summary>
    public async Task<OpsProposalHumanReviewResponse> GetProposalApprovalReviewAsync(
        string proposalId,
        CancellationToken cancellationToken = default)
        => await GetRawAsync(
            $"{ApiPrefix}/proposals/{HonuaPathSegment.Escape(proposalId, nameof(proposalId))}/approval-review",
            HonuaAdminJsonContext.Default.OpsProposalHumanReviewResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no proposal approval review.", "GetProposalApprovalReview");

    /// <summary>Approves a governed operation proposal using an optional approval capability token.</summary>
    public async Task<OpsProposalDetailResponse> ApproveProposalAsync(
        string proposalId,
        string? approvalCapability = null,
        CancellationToken cancellationToken = default)
    {
        var escapedId = HonuaPathSegment.Escape(proposalId, nameof(proposalId));
        using var message = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri($"{ApiPrefix}/proposals/{escapedId}/approve"))
        {
            Content = new StringContent(string.Empty, Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(approvalCapability))
        {
            message.Headers.TryAddWithoutValidation(ApprovalCapabilityHeader, approvalCapability.Trim());
        }

        return await SendRawJsonAsync(
            message,
            HonuaAdminJsonContext.Default.OpsProposalDetailResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no approved proposal detail.", "ApproveProposal");
    }

    /// <summary>Rejects a governed operation proposal with an operator-supplied reason.</summary>
    public async Task<OpsProposalDetailResponse> RejectProposalAsync(
        string proposalId,
        OpsProposalRejectRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Reason);

        return await PostRawAsync(
            $"{ApiPrefix}/proposals/{HonuaPathSegment.Escape(proposalId, nameof(proposalId))}/reject",
            request,
            HonuaAdminJsonContext.Default.OpsProposalRejectRequest,
            HonuaAdminJsonContext.Default.OpsProposalDetailResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no rejected proposal detail.", "RejectProposal");
    }

    /// <summary>Lists operational timeline events matching optional query filters.</summary>
    public async Task<OperateEventPageResponse> ListOperateEventsAsync(
        OperateEventQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var queryString = FormatOperateEventQuery(query);
        return await GetRawAsync(
            $"{ApiPrefix}/observability/events{queryString}",
            HonuaAdminJsonContext.Default.OperateEventPageResponse,
            cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no operate events page.", "ListOperateEvents");
    }

    private static string FormatOperateEventQuery(OperateEventQuery? query)
    {
        if (query is null)
        {
            return string.Empty;
        }

        if (query.PageSize is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(query), query.PageSize, "PageSize must be greater than zero.");
        }

        return BuildQuery(
            ("kind", TrimOrNull(query.Kind)),
            ("minSeverity", TrimOrNull(query.MinSeverity)),
            ("correlationId", TrimOrNull(query.CorrelationId)),
            ("traceId", TrimOrNull(query.TraceId)),
            ("requestId", TrimOrNull(query.RequestId)),
            ("serviceId", TrimOrNull(query.ServiceId)),
            ("layerId", query.LayerId?.ToString(CultureInfo.InvariantCulture)),
            ("resourceRef", TrimOrNull(query.ResourceRef)),
            ("actor", TrimOrNull(query.Actor)),
            ("operationId", TrimOrNull(query.OperationId)),
            ("releaseId", TrimOrNull(query.ReleaseId)),
            ("changeSetId", TrimOrNull(query.ChangeSetId)),
            ("from", query.From?.ToString("O", CultureInfo.InvariantCulture)),
            ("to", query.To?.ToString("O", CultureInfo.InvariantCulture)),
            ("pageSize", query.PageSize?.ToString(CultureInfo.InvariantCulture)));
    }

    private async Task<TResponse?> SendRawJsonAsync<TResponse>(
        HttpRequestMessage request,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);

        return JsonSerializer.Deserialize(body, responseTypeInfo);
    }

    private static string? TrimOrNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
