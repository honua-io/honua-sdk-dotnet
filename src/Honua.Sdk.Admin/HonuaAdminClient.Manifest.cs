// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Gets the admin server version metadata.</summary>
    public async Task<AdminVersionResponse> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<AdminVersionResponse>(
            $"{ApiPrefix}/version",
            HonuaAdminJsonContext.Default.ApiResponseAdminVersionResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null version response.", "GetVersion");
    }

    /// <summary>Gets the admin server capabilities metadata.</summary>
    public async Task<AdminCapabilitiesResponse> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<AdminCapabilitiesResponse>(
            $"{ApiPrefix}/capabilities",
            HonuaAdminJsonContext.Default.ApiResponseAdminCapabilitiesResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null capabilities response.", "GetCapabilities");
    }

    /// <summary>Evaluates SDK compatibility against the server capabilities.</summary>
    public async Task<ServerCompatibilityResult> CheckCompatibilityAsync(CancellationToken cancellationToken = default)
    {
        var capabilities = await GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
        return HonuaAdminCompatibility.Evaluate(capabilities);
    }

    /// <summary>Exports the metadata manifest for an optional namespace.</summary>
    public async Task<MetadataManifest> GetManifestAsync(string? ns = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(("namespace", ns));
        var data = await GetAsync<MetadataManifest>(
            $"{ApiPrefix}/manifest{query}",
            HonuaAdminJsonContext.Default.ApiResponseMetadataManifest,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null manifest.", "GetManifest");
    }

    /// <summary>Applies a metadata manifest against the server.</summary>
    public async Task<ManifestApplyResult> ApplyManifestAsync(ManifestApplyRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<ManifestApplyResult>(
            $"{ApiPrefix}/manifest/apply",
            request,
            HonuaAdminJsonContext.Default.ManifestApplyRequest,
            HonuaAdminJsonContext.Default.ApiResponseManifestApplyResult,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null apply result.", "ApplyManifest");
    }
}
