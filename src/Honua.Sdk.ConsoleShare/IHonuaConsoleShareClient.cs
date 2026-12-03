// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Console.Share;

namespace Honua.Sdk.ConsoleShare;

/// <summary>
/// Browser-safe client for the Console Share access, public-link, and embed-token
/// lifecycle surface. Wraps the server share APIs under
/// <c>/api/v1/console/shares</c>.
/// </summary>
public interface IHonuaConsoleShareClient
{
    /// <summary>
    /// Retrieves the detailed projection of a Console Share item, including
    /// grants and any active public link or embed token.
    /// Maps to <c>GET /api/v1/console/shares/{shareId}</c>.
    /// </summary>
    Task<HonuaShareItemDetail> GetShareAsync(string shareId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the access (visibility and explicit grants) of a Console Share item.
    /// Maps to <c>PUT /api/v1/console/shares/{shareId}/access</c>.
    /// </summary>
    Task<HonuaShareItemDetail> UpdateAccessAsync(string shareId, HonuaShareAccessUpdate update, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates the dependency closure for a prospective visibility change.
    /// Maps to <c>POST /api/v1/console/shares/{shareId}/access/validate</c>.
    /// </summary>
    Task<HonuaShareDependencyClosure> ValidateDependencyClosureAsync(string shareId, HonuaShareAccessUpdate update, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or replaces the public link for a Console Share item.
    /// Maps to <c>PUT /api/v1/console/shares/{shareId}/public-link</c>.
    /// </summary>
    Task<HonuaPublicLink> CreatePublicLinkAsync(string shareId, HonuaPublicLinkRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the public link for a Console Share item.
    /// Maps to <c>DELETE /api/v1/console/shares/{shareId}/public-link</c>.
    /// </summary>
    Task RevokePublicLinkAsync(string shareId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates or rotates the embed token for a Console Share item.
    /// Maps to <c>PUT /api/v1/console/shares/{shareId}/embed-token</c>.
    /// </summary>
    Task<HonuaEmbedToken> CreateEmbedTokenAsync(string shareId, HonuaEmbedTokenRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the embed token for a Console Share item.
    /// Maps to <c>DELETE /api/v1/console/shares/{shareId}/embed-token</c>.
    /// </summary>
    Task RevokeEmbedTokenAsync(string shareId, CancellationToken cancellationToken = default);
}
