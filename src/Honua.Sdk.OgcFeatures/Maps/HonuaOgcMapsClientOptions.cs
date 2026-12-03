// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Maps;

/// <summary>Configuration options for <see cref="HonuaOgcMapsClient"/>.</summary>
public sealed class HonuaOgcMapsClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default OGC API Maps path prefix (<c>/ogc/maps</c>).</summary>
    public const string DefaultBasePath = "/ogc/maps";

    /// <summary>Default maximum bytes accepted for rendered map image responses (32 MiB).</summary>
    public const long DefaultMaxImageBytes = 32L * 1024 * 1024;

    /// <summary>Default maximum bytes accepted for landing and conformance metadata responses (8 MiB).</summary>
    public const long DefaultMaxMetadataBytes = 8L * 1024 * 1024;

    /// <summary>Route path prefix for the OGC API Maps endpoints.</summary>
    public string BasePath { get; set; } = DefaultBasePath;

    /// <summary>Maximum allowed bytes for rendered map image payloads.</summary>
    public long MaxImageBytes { get; set; } = DefaultMaxImageBytes;

    /// <summary>Maximum allowed bytes for landing and conformance JSON responses.</summary>
    public long MaxMetadataBytes { get; set; } = DefaultMaxMetadataBytes;

    internal static void Validate(HonuaOgcMapsClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua OGC API Maps");
        if (options.MaxImageBytes <= 0 || options.MaxMetadataBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua OGC API Maps size limits must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua OGC API Maps");
}
