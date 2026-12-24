// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists users matching optional source, role, active, and paging filters.</summary>
    public async Task<UserListResponse> ListUsersAsync(UserListQuery? query = null, CancellationToken cancellationToken = default)
    {
        var queryString = query is null
            ? string.Empty
            : BuildQuery(
                ("source", query.Source),
                ("role", query.Role),
                ("active", query.Active.HasValue ? (query.Active.Value ? "true" : "false") : null),
                ("limit", query.Limit?.ToString(CultureInfo.InvariantCulture)),
                ("offset", query.Offset?.ToString(CultureInfo.InvariantCulture)));
        var data = await GetAsync<UserListResponse>(
            $"{ApiPrefix}/users/{queryString}",
            HonuaAdminJsonContext.Default.ApiResponseUserListResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListUsers");
    }

    /// <summary>Gets a user by identifier, or null when not found.</summary>
    public async Task<UserResponse?> GetUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException("User ID must be supplied.", nameof(userId));
        }

        using var response = await _http.GetOrFailAsync(
            CreateRequestUri($"{ApiPrefix}/users/{HonuaPathSegment.Escape(userId, nameof(userId))}"), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.Json.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponseUserResponse, "Admin API response");
        return envelope?.Data;
    }

    /// <summary>Updates the roles assigned to a user.</summary>
    public async Task<UserResponse> UpdateUserRolesAsync(string userId, UpdateUserRolesRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException("User ID must be supplied.", nameof(userId));
        }

        var data = await PutAsync<UserResponse>(
            $"{ApiPrefix}/users/{HonuaPathSegment.Escape(userId, nameof(userId))}/roles",
            request,
            HonuaAdminJsonContext.Default.UpdateUserRolesRequest,
            HonuaAdminJsonContext.Default.ApiResponseUserResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null user.", "UpdateUserRoles");
    }

    /// <summary>Deprovisions a user account.</summary>
    public Task DeprovisionUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException("User ID must be supplied.", nameof(userId));
        }

        return DeleteEnvelopeAsync($"{ApiPrefix}/users/{HonuaPathSegment.Escape(userId, nameof(userId))}", cancellationToken);
    }

    /// <summary>Gets the effective permissions resolved for a user.</summary>
    public async Task<EffectivePermissionsResponse> GetEffectivePermissionsAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException("User ID must be supplied.", nameof(userId));
        }

        var data = await GetAsync<EffectivePermissionsResponse>(
            $"{ApiPrefix}/users/{HonuaPathSegment.Escape(userId, nameof(userId))}/effective-permissions",
            HonuaAdminJsonContext.Default.ApiResponseEffectivePermissionsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null effective permissions.", "GetEffectivePermissions");
    }
}
