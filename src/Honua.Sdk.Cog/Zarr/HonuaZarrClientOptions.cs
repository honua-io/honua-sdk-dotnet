// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Cog.Zarr;

/// <summary>Configuration options for <see cref="HonuaZarrClient"/>.</summary>
public sealed class HonuaZarrClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum bytes accepted for a Zarr metadata or attributes JSON document (4 MiB).</summary>
    public const int DefaultMaxMetadataBytes = 4 * 1024 * 1024;

    /// <summary>Default maximum bytes accepted for a single Zarr chunk read or decompression (64 MiB).</summary>
    public const int DefaultMaxChunkBytes = 64 * 1024 * 1024;

    /// <summary>Maximum allowed bytes for Zarr metadata (<c>.zarray</c>, <c>.zattrs</c>, <c>zarr.json</c>) reads.</summary>
    public int MaxMetadataBytes { get; set; } = DefaultMaxMetadataBytes;

    /// <summary>Maximum allowed bytes for a single Zarr chunk read or decompression.</summary>
    public int MaxChunkBytes { get; set; } = DefaultMaxChunkBytes;

    /// <summary>Whether HTTP 403 means that a chunk or metadata document does not exist, as in object storage that the caller may not list. The default is false.</summary>
    public bool TreatForbiddenAsMissing { get; set; }

    internal static void Validate(HonuaZarrClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.BaseAddress is not null)
        {
            ValidateBaseAddress(options.BaseAddress);
        }

        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua Zarr");
        if (options.MaxMetadataBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua Zarr MaxMetadataBytes must be positive.");
        }

        if (options.MaxChunkBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua Zarr MaxChunkBytes must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
    {
        if (baseAddress is not null)
        {
            HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Zarr");
        }
    }
}
