// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Administrative API-key management.</summary>
public interface IHonuaAdminApiKeysClient
{
    /// <summary>Lists administrative API-key metadata.</summary>
    Task<IReadOnlyList<AdminApiKeyResponse>> ListApiKeysAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates an API key and returns its secret once.</summary>
    Task<AdminApiKeySecretResponse> CreateApiKeyAsync(CreateAdminApiKeyRequest request, CancellationToken cancellationToken = default);

    /// <summary>Rotates an API key and returns its new secret once.</summary>
    Task<AdminApiKeySecretResponse> RotateApiKeyAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Revokes an API key.</summary>
    Task<AdminApiKeyResponse> RevokeApiKeyAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Replaces an API key's referrer and IP restrictions; an omitted or empty list clears that restriction.</summary>
    Task<AdminApiKeyResponse> UpdateApiKeyRestrictionsAsync(
        Guid id, UpdateAdminApiKeyRestrictionsRequest restrictions, CancellationToken cancellationToken = default);

    /// <summary>Gets the kind, permissions and authentication state the server applies to an API key.</summary>
    Task<AdminApiKeyEffectivePermissionsResponse> GetApiKeyEffectivePermissionsAsync(Guid id, CancellationToken cancellationToken = default);
}
