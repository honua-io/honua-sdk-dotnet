// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Edr;

/// <summary>Configuration options for <see cref="HonuaEdrClient"/>.</summary>
public sealed class HonuaEdrClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default OGC API - EDR path prefix (<c>/edr</c>).</summary>
    public const string DefaultBasePath = "/edr";

    /// <summary>Default maximum allowed response body size in bytes (32 MiB).</summary>
    public const long DefaultMaxResponseBytes = 32L * 1024 * 1024;

    /// <summary>Base path where OGC API - EDR endpoints are mounted.</summary>
    public string BasePath { get; set; } = DefaultBasePath;

    /// <summary>Maximum allowed response body size in bytes.</summary>
    public long MaxResponseBytes { get; set; } = DefaultMaxResponseBytes;

    internal static void Validate(HonuaEdrClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua OGC API - EDR");
        if (options.MaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua OGC API - EDR MaxResponseBytes must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua OGC API - EDR");
}
