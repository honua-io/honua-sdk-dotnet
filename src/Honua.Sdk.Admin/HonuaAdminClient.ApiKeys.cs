// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Json;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists administrative API-key metadata.</summary>
    public async Task<IReadOnlyList<AdminApiKeyResponse>> ListApiKeysAsync(CancellationToken cancellationToken = default)
        => await GetAsync($"{ApiPrefix}/api-keys/", HonuaAdminJsonContext.Default.ApiResponseAdminApiKeyResponseArray, cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no API-key list.", "ListApiKeys");

    /// <summary>Creates an API key and returns its secret once.</summary>
    public async Task<AdminApiKeySecretResponse> CreateApiKeyAsync(CreateAdminApiKeyRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await PostAsync($"{ApiPrefix}/api-keys/", request, HonuaAdminJsonContext.Default.CreateAdminApiKeyRequest,
            HonuaAdminJsonContext.Default.ApiResponseAdminApiKeySecretResponse, cancellationToken).ConfigureAwait(false)
            ?? throw HonuaAdminOperationException.ForWrite("Server returned no created API key.", "CreateApiKey");
    }

    /// <summary>Rotates an API key and returns its new secret once.</summary>
    public async Task<AdminApiKeySecretResponse> RotateApiKeyAsync(Guid id, CancellationToken cancellationToken = default)
        => await PostAsync($"{ApiPrefix}/api-keys/{id:D}/rotate", HonuaAdminJsonContext.Default.ApiResponseAdminApiKeySecretResponse, cancellationToken).ConfigureAwait(false)
            ?? throw HonuaAdminOperationException.ForWrite("Server returned no rotated API key.", "RotateApiKey");

    /// <summary>Revokes an API key.</summary>
    public async Task<AdminApiKeyResponse> RevokeApiKeyAsync(Guid id, CancellationToken cancellationToken = default)
        => await PostAsync($"{ApiPrefix}/api-keys/{id:D}/revoke", HonuaAdminJsonContext.Default.ApiResponseAdminApiKeyResponse, cancellationToken).ConfigureAwait(false)
            ?? throw HonuaAdminOperationException.ForWrite("Server returned no revoked API key.", "RevokeApiKey");

    /// <summary>Replaces an API key's referrer and IP restrictions; an omitted or empty list clears that restriction.</summary>
    public async Task<AdminApiKeyResponse> UpdateApiKeyRestrictionsAsync(
        Guid id, UpdateAdminApiKeyRestrictionsRequest restrictions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(restrictions);
        using var request = new HttpRequestMessage(HttpMethod.Patch, CreateRequestUri($"{ApiPrefix}/api-keys/{id:D}/restrictions"))
        {
            Content = JsonContent.Create(restrictions, HonuaAdminJsonContext.Default.UpdateAdminApiKeyRestrictionsRequest)
        };
        return await SendEnvelopeAsync(request, HonuaAdminJsonContext.Default.ApiResponseAdminApiKeyResponse, cancellationToken).ConfigureAwait(false)
            ?? throw HonuaAdminOperationException.ForWrite("Server returned no updated API key.", "UpdateApiKeyRestrictions");
    }

    /// <summary>Gets the kind, permissions and authentication state the server applies to an API key.</summary>
    public async Task<AdminApiKeyEffectivePermissionsResponse> GetApiKeyEffectivePermissionsAsync(Guid id, CancellationToken cancellationToken = default)
        => await GetAsync($"{ApiPrefix}/api-keys/{id:D}/effective-permissions", HonuaAdminJsonContext.Default.ApiResponseAdminApiKeyEffectivePermissionsResponse, cancellationToken).ConfigureAwait(false)
            ?? throw new HonuaAdminOperationException("Server returned no effective permissions.", "GetApiKeyEffectivePermissions");
}
