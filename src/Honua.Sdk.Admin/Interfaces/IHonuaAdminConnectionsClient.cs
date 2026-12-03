// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Secure database connection administration plus encryption-key validation
/// and rotation.
/// </summary>
public interface IHonuaAdminConnectionsClient
{
    /// <summary>
    /// Lists all secure database connections.
    /// </summary>
    Task<IReadOnlyList<SecureConnectionSummary>> ListConnectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets detailed information about a secure database connection.
    /// </summary>
    Task<SecureConnectionDetail> GetConnectionAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new secure database connection.
    /// </summary>
    Task<SecureConnectionSummary> CreateConnectionAsync(CreateSecureConnectionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tests a draft connection before saving.
    /// </summary>
    Task<ConnectionTestResult> TestDraftConnectionAsync(CreateSecureConnectionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing secure database connection.
    /// </summary>
    Task<SecureConnectionSummary> UpdateConnectionAsync(string id, UpdateSecureConnectionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tests the health of an existing connection.
    /// </summary>
    Task<ConnectionTestResult> TestConnectionAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a secure database connection.
    /// </summary>
    Task DeleteConnectionAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates the encryption service.
    /// </summary>
    Task<EncryptionValidationResult> ValidateEncryptionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rotates the encryption key.
    /// </summary>
    Task<KeyRotationResult> RotateEncryptionKeyAsync(CancellationToken cancellationToken = default);
}
