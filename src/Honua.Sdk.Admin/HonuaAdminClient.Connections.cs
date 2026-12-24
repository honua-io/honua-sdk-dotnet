// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Http.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists all secure database connections.</summary>
    public async Task<IReadOnlyList<SecureConnectionSummary>> ListConnectionsAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<SecureConnectionSummary[]>(
            $"{ApiPrefix}/connections/",
            HonuaAdminJsonContext.Default.ApiResponseSecureConnectionSummaryArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListConnections");
    }

    /// <summary>Gets detailed information for a secure database connection.</summary>
    public async Task<SecureConnectionDetail> GetConnectionAsync(string id, CancellationToken cancellationToken = default)
    {
        var connectionId = NormalizeSecureConnectionId(id, nameof(id));
        var data = await GetAsync<SecureConnectionDetail>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(connectionId, nameof(connectionId))}",
            HonuaAdminJsonContext.Default.ApiResponseSecureConnectionDetail,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null connection.", "GetConnection");
    }

    /// <summary>Creates a new secure database connection.</summary>
    public async Task<SecureConnectionSummary> CreateConnectionAsync(CreateSecureConnectionRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<SecureConnectionSummary>(
            $"{ApiPrefix}/connections/",
            request,
            HonuaAdminJsonContext.Default.CreateSecureConnectionRequest,
            HonuaAdminJsonContext.Default.ApiResponseSecureConnectionSummary,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "CreateConnection");
    }

    /// <summary>Tests a draft secure database connection before saving it.</summary>
    public async Task<ConnectionTestResult> TestDraftConnectionAsync(CreateSecureConnectionRequest request, CancellationToken cancellationToken = default)
    {
        using var post = CreateReadingPost(
            $"{ApiPrefix}/connections/test",
            JsonContent.Create(request, HonuaAdminJsonContext.Default.CreateSecureConnectionRequest));
        var data = await SendEnvelopeAsync(post, HonuaAdminJsonContext.Default.ApiResponseConnectionTestResult, cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null test result.", "TestDraftConnection");
    }

    /// <summary>Updates an existing secure database connection.</summary>
    public async Task<SecureConnectionSummary> UpdateConnectionAsync(string id, UpdateSecureConnectionRequest request, CancellationToken cancellationToken = default)
    {
        var connectionId = NormalizeSecureConnectionId(id, nameof(id));
        var data = await PutAsync<SecureConnectionSummary>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(connectionId, nameof(connectionId))}",
            request,
            HonuaAdminJsonContext.Default.UpdateSecureConnectionRequest,
            HonuaAdminJsonContext.Default.ApiResponseSecureConnectionSummary,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateConnection");
    }

    /// <summary>Tests connectivity for an existing secure database connection.</summary>
    public async Task<ConnectionTestResult> TestConnectionAsync(string id, CancellationToken cancellationToken = default)
    {
        var connectionId = NormalizeSecureConnectionId(id, nameof(id));
        var data = await PostAsync<ConnectionTestResult>(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(connectionId, nameof(connectionId))}/test",
            HonuaAdminJsonContext.Default.ApiResponseConnectionTestResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null test result.", "TestConnection");
    }

    /// <summary>Deletes a secure database connection.</summary>
    public Task DeleteConnectionAsync(string id, CancellationToken cancellationToken = default)
    {
        var connectionId = NormalizeSecureConnectionId(id, nameof(id));
        return DeleteEnvelopeAsync(
            $"{ApiPrefix}/connections/{HonuaPathSegment.Escape(connectionId, nameof(connectionId))}",
            cancellationToken);
    }

    /// <summary>Validates the connection encryption service.</summary>
    public async Task<EncryptionValidationResult> ValidateEncryptionAsync(CancellationToken cancellationToken = default)
    {
        using var post = CreateReadingPost(
            $"{ApiPrefix}/connections/encryption/validate",
            EmptyDocument());
        var data = await SendEnvelopeAsync(post, HonuaAdminJsonContext.Default.ApiResponseEncryptionValidationResult, cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null validation result.", "ValidateEncryption");
    }

    /// <summary>Rotates the connection encryption key.</summary>
    public async Task<KeyRotationResult> RotateEncryptionKeyAsync(CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<KeyRotationResult>(
            $"{ApiPrefix}/connections/encryption/rotate-key",
            HonuaAdminJsonContext.Default.ApiResponseKeyRotationResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null rotation result.", "RotateEncryptionKey");
    }
}
