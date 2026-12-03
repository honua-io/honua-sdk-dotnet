// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Spec.Models;

namespace Honua.Sdk.Spec;

/// <summary>
/// Client interface for the Honua spec workspace REST API.
/// </summary>
public interface IHonuaSpecClient
{
    /// <summary>
    /// Validates spec DSL text or a canonical JSON spec document.
    /// </summary>
    Task<SpecValidateResponse> ValidateAsync(SpecValidateRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Compiles a canonical spec document into a plan.
    /// </summary>
    Task<SpecPlanResponse> PlanAsync(SpecDocumentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts an apply run and streams apply events.
    /// </summary>
    Task<SpecApplyStream> ApplyAsync(SpecDocumentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels an in-flight apply run by apply token.
    /// </summary>
    Task<SpecCancelResponse> CancelAsync(string applyToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a cached artifact by content hash.
    /// </summary>
    Task<HonuaSpecArtifact> GetArtifactAsync(string hash, CancellationToken cancellationToken = default);
}
