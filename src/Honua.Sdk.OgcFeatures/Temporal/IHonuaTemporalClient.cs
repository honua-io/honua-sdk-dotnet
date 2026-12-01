// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Temporal.Models;

namespace Honua.Sdk.OgcFeatures.Temporal;

/// <summary>Client contract for Honua temporal history discovery, as-of reads, diffs, timelines, and governed rollback.</summary>
public interface IHonuaTemporalClient
{
    /// <summary>Discovers whether a layer supports temporal history and which temporal operations are enabled.</summary>
    Task<TemporalCapabilities> GetCapabilitiesAsync(
        string serviceId,
        int layerId,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a layer's collapsed feature states as of a generation or timestamp cursor.</summary>
    Task<TemporalAsOfResult> QueryAsOfAsync(
        string serviceId,
        int layerId,
        TemporalAsOfRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Computes a classified, pageable diff of feature changes between two checkpoints.</summary>
    Task<TemporalDiffResult> DiffAsync(
        string serviceId,
        int layerId,
        TemporalDiffRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves a feature's paged revision timeline with optional attribution metadata.</summary>
    Task<TemporalTimelineResult> GetFeatureTimelineAsync(
        string serviceId,
        int layerId,
        TemporalTimelineRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Plans a governed rollback to a target checkpoint without modifying layer state.</summary>
    Task<TemporalRollbackPlan> PlanRollbackAsync(
        string serviceId,
        int layerId,
        TemporalRollbackPlanRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Executes an approved rollback as a forward corrective job.</summary>
    Task<TemporalRollbackJob> ExecuteRollbackAsync(
        string serviceId,
        int layerId,
        TemporalRollbackExecuteRequest request,
        CancellationToken cancellationToken = default);
}
