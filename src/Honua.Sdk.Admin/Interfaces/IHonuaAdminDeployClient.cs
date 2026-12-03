// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Deploy-control workflow: preflight readiness checks, deploy plans, and
/// deploy operations (submit and rollback).
/// </summary>
public interface IHonuaAdminDeployClient
{
    /// <summary>
    /// Runs preflight checks to determine deployment readiness.
    /// </summary>
    Task<DeployPreflightResult> GetDeployPreflightAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs preflight checks to determine deployment readiness.
    /// </summary>
    Task<DeployPreflightResult> GetDeployPreflightAsync(bool includeDiagnostics, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new deploy plan.
    /// </summary>
    Task<DeployPlan> CreateDeployPlanAsync(CreateDeployPlanRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new deploy operation from a plan.
    /// </summary>
    Task<DeployOperation> CreateDeployOperationAsync(CreateDeployOperationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the status of a deploy operation.
    /// </summary>
    Task<DeployOperation> GetDeployOperationAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a deploy operation for execution.
    /// </summary>
    Task<DeployOperation> SubmitDeployOperationAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a deploy operation for execution.
    /// </summary>
    Task<DeployOperation> SubmitDeployOperationAsync(string operationId, SubmitDeployOperationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back a deploy operation.
    /// </summary>
    Task<DeployOperation> RollbackDeployOperationAsync(string operationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back a deploy operation.
    /// </summary>
    Task<DeployOperation> RollbackDeployOperationAsync(string operationId, RollbackDeployOperationRequest request, CancellationToken cancellationToken = default);
}
