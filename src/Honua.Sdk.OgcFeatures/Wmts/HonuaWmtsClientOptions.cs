// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Wmts;

/// <summary>Configuration options for <see cref="HonuaWmtsClient"/>.</summary>
public sealed class HonuaWmtsClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum bytes accepted for a WMTS tile response (16 MiB).</summary>
    public const long DefaultMaxTileBytes = 16L * 1024 * 1024;

    /// <summary>Default maximum bytes accepted for a WMTS GetCapabilities XML response (8 MiB).</summary>
    public const long DefaultMaxCapabilitiesBytes = 8L * 1024 * 1024;

    /// <summary>Route path template for service-scoped WMTS requests, defaulting to <c>/ogc/services/{serviceId}/wmts</c>.</summary>
    public string EndpointPathTemplate { get; set; } = "/ogc/services/{serviceId}/wmts";

    /// <summary>Maximum allowed bytes for WMTS tile payloads.</summary>
    public long MaxTileBytes { get; set; } = DefaultMaxTileBytes;

    /// <summary>Maximum allowed bytes for WMTS GetCapabilities XML payloads.</summary>
    public long MaxCapabilitiesBytes { get; set; } = DefaultMaxCapabilitiesBytes;

    internal static void Validate(HonuaWmtsClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua WMTS");
        if (options.MaxTileBytes <= 0 || options.MaxCapabilitiesBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua WMTS size limits must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua WMTS");
}
