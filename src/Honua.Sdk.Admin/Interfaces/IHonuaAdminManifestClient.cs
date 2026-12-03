// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Metadata-manifest export and apply.
/// </summary>
public interface IHonuaAdminManifestClient
{
    /// <summary>
    /// Exports the metadata manifest.
    /// </summary>
    Task<MetadataManifest> GetManifestAsync(string? ns = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a metadata manifest.
    /// </summary>
    Task<ManifestApplyResult> ApplyManifestAsync(ManifestApplyRequest request, CancellationToken cancellationToken = default);
}
