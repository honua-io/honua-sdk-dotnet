// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// License status, entitlements, and replacement-license upload.
/// </summary>
public interface IHonuaAdminLicenseClient
{
    /// <summary>
    /// Gets the active license status.
    /// </summary>
    Task<LicenseStatusResponse> GetLicenseStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets active license entitlements.
    /// </summary>
    Task<IReadOnlyList<LicenseEntitlement>> GetLicenseEntitlementsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Uploads a replacement license file.
    /// </summary>
    Task<LicenseStatusResponse> UploadLicenseAsync(byte[] bytes, CancellationToken cancellationToken = default);
}
