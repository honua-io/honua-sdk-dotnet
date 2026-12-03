// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Optional advanced editing-rule contract for providers that expose validation metadata and edit sessions.
/// </summary>
public interface IHonuaFeatureEditingRulesClient
{
    /// <summary>
    /// Provider name for diagnostics and provider selection.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Provider edit capabilities exposed by this client.
    /// </summary>
    FeatureEditCapabilities EditCapabilities { get; }

    /// <summary>
    /// Gets structured editing-rule metadata for a source.
    /// </summary>
    Task<FeatureEditingRulesMetadata> GetEditingRulesAsync(
        FeatureEditingRulesRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates edits without necessarily committing them.
    /// </summary>
    Task<FeatureEditValidationResponse> ValidateEditsAsync(
        FeatureEditValidationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a branch or version-aware edit session.
    /// </summary>
    Task<FeatureEditSession> StartEditSessionAsync(
        FeatureEditSessionStartRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits a branch or version-aware edit session.
    /// </summary>
    Task CommitEditSessionAsync(
        FeatureEditSessionCompleteRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back a branch or version-aware edit session.
    /// </summary>
    Task RollbackEditSessionAsync(
        FeatureEditSessionCompleteRequest request,
        CancellationToken cancellationToken = default);
}
