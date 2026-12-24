// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Abstractions.Http;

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
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListRoles");
    }

    /// <summary>Gets a single RBAC role by identifier, or null when not found.</summary>
    public async Task<RoleResponse?> GetRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetOrFailAsync(
            CreateRequestUri($"{ApiPrefix}/roles/{roleId:D}"), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");
        AdminHttpHelper.EnsureEnvelopeSucceeded(response, body);

        var envelope = AdminHttpHelper.Json.ReadOrDefault(body, HonuaAdminJsonContext.Default.ApiResponseRoleResponse, "Admin API response");
        return envelope?.Data;
    }

    /// <summary>Creates a new RBAC role.</summary>
    public async Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<RoleResponse>(
            $"{ApiPrefix}/roles/",
            request,
            HonuaAdminJsonContext.Default.CreateRoleRequest,
            HonuaAdminJsonContext.Default.ApiResponseRoleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null role.", "CreateRole");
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
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null role.", "UpdateRole");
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
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "GetRolePermissions");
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
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned no data.", "SetRolePermissions");
    }
}
