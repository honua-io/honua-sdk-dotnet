// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.GeoServices.MapServer;

/// <summary>Configuration options for <see cref="HonuaMapServerClient"/>.</summary>
public sealed class HonuaMapServerClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum image payload size accepted from MapServer export/tile endpoints (32 MiB).</summary>
    public const long DefaultMaxImageBytes = 32L * 1024 * 1024;

    /// <summary>Maximum allowed bytes for exported map images and raster tiles.</summary>
    public long MaxImageBytes { get; set; } = DefaultMaxImageBytes;

    internal static void Validate(HonuaMapServerClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua MapServer");
        if (options.MaxImageBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua MapServer MaxImageBytes must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua MapServer");
}
