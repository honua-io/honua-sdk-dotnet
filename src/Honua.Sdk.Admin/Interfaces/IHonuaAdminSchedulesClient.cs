// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Admin client for managing scheduled workflow publications and ad-hoc runs.</summary>
public interface IHonuaAdminSchedulesClient
{
    /// <summary>Lists all workflow publications registered on the server.</summary>
    Task<IReadOnlyList<WorkflowPublicationResponse>> ListWorkflowPublicationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists workflow publications whose target is <see cref="WorkflowPublicationTarget.Schedule"/>.</summary>
    Task<IReadOnlyList<WorkflowPublicationResponse>> ListScheduledWorkflowPublicationsAsync(CancellationToken cancellationToken = default);

    /// <summary>Publishes a workflow version with a recurring cron schedule.</summary>
    Task<WorkflowPublicationResponse> PublishScheduledWorkflowAsync(PublishWorkflowScheduleRequest request, CancellationToken cancellationToken = default);

    /// <summary>Updates the active or disabled status of a workflow publication.</summary>
    Task<WorkflowPublicationResponse> SetWorkflowPublicationStatusAsync(string publicationId, WorkflowPublicationStatus status, CancellationToken cancellationToken = default);

    /// <summary>Pauses a workflow publication by setting its status to <see cref="WorkflowPublicationStatus.Disabled"/>.</summary>
    Task<WorkflowPublicationResponse> PauseWorkflowPublicationAsync(string publicationId, CancellationToken cancellationToken = default);

    /// <summary>Resumes a workflow publication by setting its status to <see cref="WorkflowPublicationStatus.Active"/>.</summary>
    Task<WorkflowPublicationResponse> ResumeWorkflowPublicationAsync(string publicationId, CancellationToken cancellationToken = default);

    /// <summary>Triggers an immediate execution of a workflow publication.</summary>
    Task<WorkflowPublicationRunResult> RunWorkflowPublicationAsync(string publicationId, RunWorkflowPublicationRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Deletes a workflow publication and returns the removed descriptor.</summary>
    Task<WorkflowPublicationResponse> DeleteWorkflowPublicationAsync(string publicationId, CancellationToken cancellationToken = default);
}
