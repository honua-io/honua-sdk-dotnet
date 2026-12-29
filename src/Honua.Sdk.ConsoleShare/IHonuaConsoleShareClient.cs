// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Console.Share;

namespace Honua.Sdk.ConsoleShare;

/// <summary>Client for who can reach Console content: access tier, public links and embeds.</summary>
public interface IHonuaConsoleShareClient
{
    /// <summary>Reads who can reach Console content. Maps to <c>GET /api/v1/console/content/{id}/share</c>.</summary>
    Task<HonuaShareDetail> GetShareAsync(string itemId, CancellationToken cancellationToken = default);

    /// <summary>Changes who can reach Console content; a dependency that blocks the change is reported as a conflict. Maps to <c>PUT /api/v1/console/content/{id}/share/access</c>.</summary>
    Task<HonuaShareDetail> UpdateAccessAsync(string itemId, HonuaShareAccessUpdate update, CancellationToken cancellationToken = default);

    /// <summary>Checks, without a change, whether everything Console content depends on can be shared with an audience. Maps to <c>GET /api/v1/console/content/{id}/share/dependencies</c>.</summary>
    Task<HonuaShareDependencyClosure> GetDependencyClosureAsync(string itemId, HonuaConsoleShareAccessTier targetTier, CancellationToken cancellationToken = default);

    /// <summary>Lists the public links of Console content, without their secret token values. Maps to <c>GET /api/v1/console/content/{id}/share/link</c>.</summary>
    Task<IReadOnlyList<HonuaPublicLink>> ListPublicLinksAsync(string itemId, CancellationToken cancellationToken = default);

    /// <summary>Creates a public link and returns its secret token once. The access tier must already be public. Maps to <c>POST /api/v1/console/content/{id}/share/link</c>.</summary>
    Task<HonuaPublicLink> CreatePublicLinkAsync(string itemId, HonuaPublicLinkRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Revokes one public link. Maps to <c>DELETE /api/v1/console/content/{id}/share/link/{tokenId}</c>.</summary>
    Task RevokePublicLinkAsync(string itemId, string tokenId, CancellationToken cancellationToken = default);

    /// <summary>Enables or disables embedding. Maps to <c>PUT /api/v1/console/content/{id}/share/embed</c>.</summary>
    Task<HonuaShareDetail> UpdateEmbedAsync(string itemId, HonuaEmbedUpdate update, CancellationToken cancellationToken = default);

    /// <summary>Creates an embed token and returns its secret value once. Embedding must already be enabled. Maps to <c>POST /api/v1/console/content/{id}/share/embed</c>.</summary>
    Task<HonuaEmbedToken> CreateEmbedTokenAsync(string itemId, HonuaEmbedTokenRequest request, CancellationToken cancellationToken = default);
}
