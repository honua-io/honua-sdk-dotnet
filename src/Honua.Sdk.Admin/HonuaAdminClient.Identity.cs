// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists all configured OIDC identity providers.</summary>
    public async Task<IReadOnlyList<OidcProviderResponse>> ListOidcProvidersAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<OidcProviderResponse[]>(
            $"{ApiPrefix}/oidc/providers",
            HonuaAdminJsonContext.Default.ApiResponseOidcProviderResponseArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListOidcProviders");
    }

    /// <summary>Gets a single OIDC identity provider by identifier, or null when not found.</summary>
    public async Task<OidcProviderResponse?> GetOidcProviderAsync(Guid providerId, CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetOrFailAsync(
            CreateRequestUri($"{ApiPrefix}/oidc/providers/{providerId:D}"), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.Json.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponseOidcProviderResponse, "Admin API response");
        return envelope?.Data;
    }

    /// <summary>Creates a new OIDC identity provider.</summary>
    public async Task<OidcProviderResponse> CreateOidcProviderAsync(CreateOidcProviderRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<OidcProviderResponse>(
            $"{ApiPrefix}/oidc/providers",
            request,
            HonuaAdminJsonContext.Default.CreateOidcProviderRequest,
            HonuaAdminJsonContext.Default.ApiResponseOidcProviderResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null provider.", "CreateOidcProvider");
    }

    /// <summary>Updates an existing OIDC identity provider.</summary>
    public async Task<OidcProviderResponse> UpdateOidcProviderAsync(Guid providerId, UpdateOidcProviderRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<OidcProviderResponse>(
            $"{ApiPrefix}/oidc/providers/{providerId:D}",
            request,
            HonuaAdminJsonContext.Default.UpdateOidcProviderRequest,
            HonuaAdminJsonContext.Default.ApiResponseOidcProviderResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null provider.", "UpdateOidcProvider");
    }

    /// <summary>Deletes an OIDC identity provider.</summary>
    public Task DeleteOidcProviderAsync(Guid providerId, CancellationToken cancellationToken = default)
        => DeleteEnvelopeAsync($"{ApiPrefix}/oidc/providers/{providerId:D}", cancellationToken);

    /// <summary>Tests discovery and connectivity for an OIDC identity provider.</summary>
    public async Task<OidcProviderTestResponse> TestOidcProviderAsync(Guid providerId, CancellationToken cancellationToken = default)
    {
        using var post = CreateReadingPost(
            $"{ApiPrefix}/oidc/providers/{providerId:D}/test",
            EmptyDocument());
        var data = await SendEnvelopeAsync(post, HonuaAdminJsonContext.Default.ApiResponseOidcProviderTestResponse, cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null provider test result.", "TestOidcProvider");
    }

    /// <summary>Gets the summary of configured identity providers.</summary>
    public async Task<IdentityProvidersResponse> GetIdentityProvidersAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<IdentityProvidersResponse>(
            $"{ApiPrefix}/identity/providers",
            HonuaAdminJsonContext.Default.ApiResponseIdentityProvidersResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "GetIdentityProviders");
    }

    /// <summary>Tests a configured identity provider by provider type.</summary>
    public async Task<IdentityProviderTestResult> TestIdentityProviderAsync(string providerType, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(providerType))
        {
            throw new ArgumentException("Provider type must be supplied.", nameof(providerType));
        }

        var data = await GetAsync<IdentityProviderTestResult>(
            $"{ApiPrefix}/identity/providers/{HonuaPathSegment.Escape(providerType, nameof(providerType))}/test",
            HonuaAdminJsonContext.Default.ApiResponseIdentityProviderTestResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null provider test result.", "TestIdentityProvider");
    }
}
