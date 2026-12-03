// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Server version, capabilities, and SDK/server compatibility checks.
/// </summary>
public interface IHonuaAdminCompatibilityClient
{
    /// <summary>
    /// Gets the admin API version information.
    /// </summary>
    Task<AdminVersionResponse> GetVersionAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the admin API capabilities.
    /// </summary>
    Task<AdminCapabilitiesResponse> GetCapabilitiesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the connected server is supported by this SDK baseline.
    /// </summary>
    Task<ServerCompatibilityResult> CheckCompatibilityAsync(CancellationToken cancellationToken = default);
}
