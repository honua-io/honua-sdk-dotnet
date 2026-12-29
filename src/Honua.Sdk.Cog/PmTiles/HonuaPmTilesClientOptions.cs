// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Cog.PmTiles;

/// <summary>Configuration options for <see cref="HonuaPmTilesClient"/>.</summary>
public sealed class HonuaPmTilesClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum bytes accepted when reading a PMTiles header, metadata, or directory (16 MiB).</summary>
    public const int DefaultMaxDirectoryBytes = 16 * 1024 * 1024;

    /// <summary>Default maximum bytes accepted for a single decoded PMTiles tile payload (32 MiB).</summary>
    public const int DefaultMaxTileBytes = 32 * 1024 * 1024;

    /// <summary>Default maximum leaf directory hops traversed for a tile lookup.</summary>
    public const int DefaultMaxLeafDirectoryDepth = 4;

    /// <summary>Default number of archives whose header and root directory are kept in memory.</summary>
    public const int DefaultMaxCachedArchives = 64;

    /// <summary>Server-relative base path for Honua managed PMTiles range proxy routes.</summary>
    public string PmTilesApiPath { get; set; } = "/api/v1/tiles/pmtiles";

    /// <summary>Maximum allowed bytes for header, JSON metadata, or decompressed directory reads.</summary>
    public int MaxDirectoryBytes { get; set; } = DefaultMaxDirectoryBytes;

    /// <summary>Maximum allowed bytes for a single tile payload read or decompression.</summary>
    public int MaxTileBytes { get; set; } = DefaultMaxTileBytes;

    /// <summary>Maximum leaf directory indirections allowed during a single tile lookup.</summary>
    public int MaxLeafDirectoryDepth { get; set; } = DefaultMaxLeafDirectoryDepth;

    /// <summary>Maximum number of archives whose header and root directory are kept in memory; the least recently used is dropped.</summary>
    public int MaxCachedArchives { get; set; } = DefaultMaxCachedArchives;

    internal static void Validate(HonuaPmTilesClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.BaseAddress is not null)
        {
            ValidateBaseAddress(options.BaseAddress);
        }

        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua PMTiles");
        if (options.MaxDirectoryBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua PMTiles MaxDirectoryBytes must be positive.");
        }

        if (options.MaxTileBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua PMTiles MaxTileBytes must be positive.");
        }

        if (options.MaxLeafDirectoryDepth < 1 || options.MaxLeafDirectoryDepth > 16)
        {
            throw new HonuaConfigurationException("Honua PMTiles MaxLeafDirectoryDepth must be between 1 and 16.");
        }

        if (options.MaxCachedArchives <= 0)
        {
            throw new HonuaConfigurationException("Honua PMTiles MaxCachedArchives must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
    {
        if (baseAddress is not null)
        {
            HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua PMTiles");
        }
    }
}
