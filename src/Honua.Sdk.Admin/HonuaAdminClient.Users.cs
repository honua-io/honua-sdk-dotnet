// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Admin.Models;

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
        return RequireReadData(data, "ListUsers");
    }

    /// <summary>Gets a user by identifier, or null when not found.</summary>
    public Task<UserResponse?> GetUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeRequiredId(userId, nameof(userId), "User ID");
        return GetOrNullAsync(
            $"{ApiPrefix}/users/{escapedId}",
            HonuaAdminJsonContext.Default.ApiResponseUserResponse,
            cancellationToken);
    }

    /// <summary>Updates the roles assigned to a user.</summary>
    public async Task<UserResponse> UpdateUserRolesAsync(string userId, UpdateUserRolesRequest request, CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeRequiredId(userId, nameof(userId), "User ID");
        var data = await PutAsync<UserResponse>(
            $"{ApiPrefix}/users/{escapedId}/roles",
            request,
            HonuaAdminJsonContext.Default.UpdateUserRolesRequest,
            HonuaAdminJsonContext.Default.ApiResponseUserResponse,
            cancellationToken).ConfigureAwait(false);
        return RequireWriteData(data, "UpdateUserRoles", "Server returned null user.");
    }

    /// <summary>Deprovisions a user account.</summary>
    public Task DeprovisionUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeRequiredId(userId, nameof(userId), "User ID");
        return DeleteEnvelopeAsync($"{ApiPrefix}/users/{escapedId}", cancellationToken);
    }

    /// <summary>Gets the effective permissions resolved for a user.</summary>
    public async Task<EffectivePermissionsResponse> GetEffectivePermissionsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var escapedId = EscapeRequiredId(userId, nameof(userId), "User ID");
        var data = await GetAsync<EffectivePermissionsResponse>(
            $"{ApiPrefix}/users/{escapedId}/effective-permissions",
            HonuaAdminJsonContext.Default.ApiResponseEffectivePermissionsResponse,
            cancellationToken).ConfigureAwait(false);
        return RequireReadData(data, "GetEffectivePermissions", "Server returned null effective permissions.");
    }
}
