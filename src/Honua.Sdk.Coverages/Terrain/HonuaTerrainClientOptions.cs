// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Coverages.Terrain;

/// <summary>Configuration options for the Honua Terrain client (Terrain-RGB and Quantized-Mesh).</summary>
public sealed class HonuaTerrainClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum terrain tile payload size in bytes (32 MiB).</summary>
    public const long DefaultMaxTileBytes = 32L * 1024 * 1024;

    /// <summary>Maximum terrain tile payload size in bytes.</summary>
    public long MaxTileBytes { get; set; } = DefaultMaxTileBytes;

    internal static void Validate(HonuaTerrainClientOptions options)
    {
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua Terrain");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua Terrain");
        if (options.MaxTileBytes <= 0)
        {
            throw new HonuaConfigurationException($"{nameof(MaxTileBytes)} must be greater than zero.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Terrain");
}
