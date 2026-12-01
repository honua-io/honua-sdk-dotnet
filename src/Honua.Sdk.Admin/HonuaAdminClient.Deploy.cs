// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Runs deployment preflight checks with default diagnostics settings.</summary>
    public async Task<DeployPreflightResult> GetDeployPreflightAsync(CancellationToken cancellationToken = default)
        => await GetDeployPreflightAsync(includeDiagnostics: false, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs deployment preflight checks with optional diagnostics output.</summary>
    public async Task<DeployPreflightResult> GetDeployPreflightAsync(bool includeDiagnostics, CancellationToken cancellationToken = default)
    {
        var query = includeDiagnostics ? BuildQuery(("includeDiagnostics", "true")) : string.Empty;
        var data = await GetRawAsync<DeployPreflightResult>(
            $"{ApiPrefix}/deploy/preflight{query}",
            HonuaAdminJsonContext.Default.DeployPreflightResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null preflight result.", "GetDeployPreflight");
    }

    /// <summary>Creates a deployment plan.</summary>
    public async Task<DeployPlan> CreateDeployPlanAsync(CreateDeployPlanRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync(
            $"{ApiPrefix}/deploy/plan",
            request,
            HonuaAdminJsonContext.Default.CreateDeployPlanRequest,
            HonuaAdminJsonContext.Default.DeployPlan,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy plan.", "CreateDeployPlan");
    }

    /// <summary>Creates a deployment operation.</summary>
    public async Task<DeployOperation> CreateDeployOperationAsync(CreateDeployOperationRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync(
            $"{ApiPrefix}/deploy/operations",
            request,
            HonuaAdminJsonContext.Default.CreateDeployOperationRequest,
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "CreateDeployOperation");
    }

    /// <summary>Gets a deployment operation by identifier.</summary>
    public async Task<DeployOperation> GetDeployOperationAsync(string operationId, CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync<DeployOperation>(
            $"{ApiPrefix}/deploy/operations/{HonuaPathSegment.Escape(operationId, nameof(operationId))}",
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "GetDeployOperation");
    }

    /// <summary>Submits a deployment operation with default options.</summary>
    public async Task<DeployOperation> SubmitDeployOperationAsync(string operationId, CancellationToken cancellationToken = default)
        => await SubmitDeployOperationAsync(operationId, new SubmitDeployOperationRequest(), cancellationToken).ConfigureAwait(false);

    /// <summary>Submits a deployment operation for execution.</summary>
    public async Task<DeployOperation> SubmitDeployOperationAsync(string operationId, SubmitDeployOperationRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync<DeployOperation>(
            $"{ApiPrefix}/deploy/operations/{HonuaPathSegment.Escape(operationId, nameof(operationId))}/submit",
            request,
            HonuaAdminJsonContext.Default.SubmitDeployOperationRequest,
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "SubmitDeployOperation");
    }

    /// <summary>Rolls back a deployment operation with default options.</summary>
    public async Task<DeployOperation> RollbackDeployOperationAsync(string operationId, CancellationToken cancellationToken = default)
        => await RollbackDeployOperationAsync(operationId, new RollbackDeployOperationRequest(), cancellationToken).ConfigureAwait(false);

    /// <summary>Rolls back a deployment operation.</summary>
    public async Task<DeployOperation> RollbackDeployOperationAsync(string operationId, RollbackDeployOperationRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostRawAsync<DeployOperation>(
            $"{ApiPrefix}/deploy/operations/{HonuaPathSegment.Escape(operationId, nameof(operationId))}/rollback",
            request,
            HonuaAdminJsonContext.Default.RollbackDeployOperationRequest,
            HonuaAdminJsonContext.Default.DeployOperation,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null deploy operation.", "RollbackDeployOperation");
    }
}
