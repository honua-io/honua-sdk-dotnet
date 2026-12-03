// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// OIDC provider configuration and identity-provider catalog management.
/// </summary>
public interface IHonuaAdminIdentityClient
{
    /// <summary>
    /// Lists configured OIDC providers.
    /// </summary>
    Task<IReadOnlyList<OidcProviderResponse>> ListOidcProvidersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a configured OIDC provider by identifier.
    /// </summary>
    Task<OidcProviderResponse?> GetOidcProviderAsync(Guid providerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a configured OIDC provider.
    /// </summary>
    Task<OidcProviderResponse> CreateOidcProviderAsync(CreateOidcProviderRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a configured OIDC provider.
    /// </summary>
    Task<OidcProviderResponse> UpdateOidcProviderAsync(Guid providerId, UpdateOidcProviderRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a configured OIDC provider.
    /// </summary>
    Task DeleteOidcProviderAsync(Guid providerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tests a configured OIDC provider.
    /// </summary>
    Task<OidcProviderTestResponse> TestOidcProviderAsync(Guid providerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets identity provider catalog status.
    /// </summary>
    Task<IdentityProvidersResponse> GetIdentityProvidersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Tests a provider type from the identity provider catalog.
    /// </summary>
    Task<IdentityProviderTestResult> TestIdentityProviderAsync(string providerType, CancellationToken cancellationToken = default);
}
