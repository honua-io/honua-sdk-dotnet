// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists all RBAC roles.</summary>
    public async Task<IReadOnlyList<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<RoleResponse[]>(
            $"{ApiPrefix}/roles/",
            HonuaAdminJsonContext.Default.ApiResponseRoleResponseArray,
            cancellationToken).ConfigureAwait(false);
        return RequireReadData(data, "ListRoles");
    }

    /// <summary>Gets a single RBAC role by identifier, or null when not found.</summary>
    public Task<RoleResponse?> GetRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
        => GetOrNullAsync(
            $"{ApiPrefix}/roles/{roleId:D}",
            HonuaAdminJsonContext.Default.ApiResponseRoleResponse,
            cancellationToken);

    /// <summary>Creates a new RBAC role.</summary>
    public async Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<RoleResponse>(
            $"{ApiPrefix}/roles/",
            request,
            HonuaAdminJsonContext.Default.CreateRoleRequest,
            HonuaAdminJsonContext.Default.ApiResponseRoleResponse,
            cancellationToken).ConfigureAwait(false);
        return RequireWriteData(data, "CreateRole", "Server returned null role.");
    }

    /// <summary>Updates an existing RBAC role.</summary>
    public async Task<RoleResponse> UpdateRoleAsync(Guid roleId, UpdateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<RoleResponse>(
            $"{ApiPrefix}/roles/{roleId:D}",
            request,
            HonuaAdminJsonContext.Default.UpdateRoleRequest,
            HonuaAdminJsonContext.Default.ApiResponseRoleResponse,
            cancellationToken).ConfigureAwait(false);
        return RequireWriteData(data, "UpdateRole", "Server returned null role.");
    }

    /// <summary>Deletes an RBAC role.</summary>
    public Task DeleteRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
        => DeleteEnvelopeAsync($"{ApiPrefix}/roles/{roleId:D}", cancellationToken);

    /// <summary>Gets the permission grants assigned to an RBAC role.</summary>
    public async Task<IReadOnlyList<PermissionGrantResponse>> GetRolePermissionsAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<PermissionGrantResponse[]>(
            $"{ApiPrefix}/roles/{roleId:D}/permissions",
            HonuaAdminJsonContext.Default.ApiResponsePermissionGrantResponseArray,
            cancellationToken).ConfigureAwait(false);
        return RequireReadData(data, "GetRolePermissions");
    }

    /// <summary>Replaces the permission grants assigned to an RBAC role.</summary>
    public async Task<IReadOnlyList<PermissionGrantResponse>> SetRolePermissionsAsync(Guid roleId, SetPermissionsRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<PermissionGrantResponse[]>(
            $"{ApiPrefix}/roles/{roleId:D}/permissions",
            request,
            HonuaAdminJsonContext.Default.SetPermissionsRequest,
            HonuaAdminJsonContext.Default.ApiResponsePermissionGrantResponseArray,
            cancellationToken).ConfigureAwait(false);
        return RequireWriteData(data, "SetRolePermissions");
    }
}
