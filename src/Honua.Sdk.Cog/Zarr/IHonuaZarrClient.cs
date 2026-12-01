// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Cog.Zarr;

/// <summary>Pure .NET, AOT-safe HTTP client for Zarr v2 and v3 metadata, attributes, and chunk reads.</summary>
public interface IHonuaZarrClient
{
    /// <summary>Reads Zarr v3 (<c>zarr.json</c>) or Zarr v2 (<c>.zarray</c>/<c>.zgroup</c>) metadata from an absolute store URL.</summary>
    Task<ZarrArrayMetadata> GetMetadataAsync(Uri storeUrl, string? arrayPath = null, CancellationToken cancellationToken = default);

    /// <summary>Reads Zarr v3 or v2 metadata relative to the configured client base address.</summary>
    Task<ZarrArrayMetadata> GetMetadataAsync(string? arrayPath = null, CancellationToken cancellationToken = default);

    /// <summary>Reads Zarr v3 inline attributes or Zarr v2 <c>.zattrs</c> JSON from an absolute store URL.</summary>
    Task<JsonElement> GetAttributesAsync(Uri storeUrl, string? arrayPath = null, CancellationToken cancellationToken = default);

    /// <summary>Reads Zarr attributes JSON relative to the configured client base address.</summary>
    Task<JsonElement> GetAttributesAsync(string? arrayPath = null, CancellationToken cancellationToken = default);

    /// <summary>Reads a single chunk from an absolute Zarr store URL, returning <c>null</c> when the chunk does not exist.</summary>
    Task<ZarrChunkResponse?> ReadChunkAsync(Uri storeUrl, ZarrChunkRequest request, CancellationToken cancellationToken = default);

    /// <summary>Reads a single chunk relative to the configured client base address, returning <c>null</c> when absent.</summary>
    Task<ZarrChunkResponse?> ReadChunkAsync(ZarrChunkRequest request, CancellationToken cancellationToken = default);
}
