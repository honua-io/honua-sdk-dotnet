// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient : IHonuaAdminSchedulesClient
{
    private const string ConsolePrefix = "/api/v1/console";

    /// <summary>Lists all workflow publications registered on the server.</summary>
    public async Task<IReadOnlyList<WorkflowPublicationResponse>> ListWorkflowPublicationsAsync(
        CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<WorkflowPublicationListResponse>(
            $"{ConsolePrefix}/workflow-publications",
            HonuaAdminJsonContext.Default.ApiResponseWorkflowPublicationListResponse,
            cancellationToken).ConfigureAwait(false);
        return data?.Items ?? throw new HonuaAdminOperationException("Server returned no data.", "ListWorkflowPublications");
    }

    /// <summary>Lists workflow publications whose target is <see cref="WorkflowPublicationTarget.Schedule"/>.</summary>
    public async Task<IReadOnlyList<WorkflowPublicationResponse>> ListScheduledWorkflowPublicationsAsync(
        CancellationToken cancellationToken = default)
    {
        var all = await ListWorkflowPublicationsAsync(cancellationToken).ConfigureAwait(false);
        return all.Where(static item => item.Target == WorkflowPublicationTarget.Schedule).ToArray();
    }

    /// <summary>Publishes a workflow version with a recurring cron schedule.</summary>
    public async Task<WorkflowPublicationResponse> PublishScheduledWorkflowAsync(
        PublishWorkflowScheduleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Schedule);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(request.PackageVersion, 0, nameof(request));
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Schedule.CronExpression, nameof(request));

        var escapedPackageId = HonuaPathSegment.Escape(request.PackageId, nameof(request.PackageId));
        var wire = new PublishWorkflowPackageWireRequest
        {
            PublicationId = request.PublicationId,
            Target = WorkflowPublicationTarget.Schedule,
            Schedule = request.Schedule,
            Enabled = request.Enabled,
        };

        var data = await PostAsync<WorkflowPublicationResponse>(
            $"{ConsolePrefix}/workflow-packages/{escapedPackageId}/versions/{request.PackageVersion}/publish",
            wire,
            HonuaAdminJsonContext.Default.PublishWorkflowPackageWireRequest,
            HonuaAdminJsonContext.Default.ApiResponseWorkflowPublicationResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null workflow publication.", "PublishScheduledWorkflow");
    }

    /// <summary>Updates the active or disabled status of a workflow publication.</summary>
    public async Task<WorkflowPublicationResponse> SetWorkflowPublicationStatusAsync(
        string publicationId,
        WorkflowPublicationStatus status,
        CancellationToken cancellationToken = default)
    {
        var escapedId = HonuaPathSegment.Escape(publicationId, nameof(publicationId));
        var wire = new SetWorkflowPublicationStatusWireRequest { Status = status };
        var data = await PostAsync<WorkflowPublicationResponse>(
            $"{ConsolePrefix}/workflow-publications/{escapedId}/status",
            wire,
            HonuaAdminJsonContext.Default.SetWorkflowPublicationStatusWireRequest,
            HonuaAdminJsonContext.Default.ApiResponseWorkflowPublicationResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null workflow publication.", "SetWorkflowPublicationStatus");
    }

    /// <summary>Pauses a workflow publication by setting its status to <see cref="WorkflowPublicationStatus.Disabled"/>.</summary>
    public Task<WorkflowPublicationResponse> PauseWorkflowPublicationAsync(
        string publicationId,
        CancellationToken cancellationToken = default)
        => SetWorkflowPublicationStatusAsync(publicationId, WorkflowPublicationStatus.Disabled, cancellationToken);

    /// <summary>Resumes a workflow publication by setting its status to <see cref="WorkflowPublicationStatus.Active"/>.</summary>
    public Task<WorkflowPublicationResponse> ResumeWorkflowPublicationAsync(
        string publicationId,
        CancellationToken cancellationToken = default)
        => SetWorkflowPublicationStatusAsync(publicationId, WorkflowPublicationStatus.Active, cancellationToken);

    /// <summary>Triggers an immediate execution of a workflow publication.</summary>
    public async Task<WorkflowPublicationRunResult> RunWorkflowPublicationAsync(
        string publicationId,
        RunWorkflowPublicationRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var escapedId = HonuaPathSegment.Escape(publicationId, nameof(publicationId));
        var data = await PostAsync<WorkflowPublicationRunResult>(
            $"{ConsolePrefix}/workflow-publications/{escapedId}/runs",
            request ?? new RunWorkflowPublicationRequest(),
            HonuaAdminJsonContext.Default.RunWorkflowPublicationRequest,
            HonuaAdminJsonContext.Default.ApiResponseWorkflowPublicationRunResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null workflow publication run result.", "RunWorkflowPublication");
    }

    /// <summary>Deletes a workflow publication and returns the removed descriptor.</summary>
    public async Task<WorkflowPublicationResponse> DeleteWorkflowPublicationAsync(
        string publicationId,
        CancellationToken cancellationToken = default)
    {
        var escapedId = HonuaPathSegment.Escape(publicationId, nameof(publicationId));
        using var response = await _http.DeleteOrFailAsync(
            CreateRequestUri($"{ConsolePrefix}/workflow-publications/{escapedId}"),
            cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.WriteJson.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponseWorkflowPublicationResponse, "Admin API response");
        return envelope?.Data ?? throw HonuaAdminOperationException.ForWrite("Server returned null workflow publication.", "DeleteWorkflowPublication");
    }
}
