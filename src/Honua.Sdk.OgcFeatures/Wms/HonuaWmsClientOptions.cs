// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Wms;

/// <summary>Configuration options for <see cref="HonuaWmsClient"/>.</summary>
public sealed class HonuaWmsClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum bytes accepted for a WMS GetMap image response (32 MiB).</summary>
    public const long DefaultMaxImageBytes = 32L * 1024 * 1024;

    /// <summary>Default maximum bytes accepted for WMS XML capabilities or GetFeatureInfo responses (8 MiB).</summary>
    public const long DefaultMaxMetadataBytes = 8L * 1024 * 1024;

    /// <summary>Default WMS protocol version (<c>1.3.0</c>).</summary>
    public string DefaultVersion { get; set; } = "1.3.0";

    /// <summary>Route path template for service-scoped WMS requests, defaulting to <c>/ogc/services/{serviceId}/wms</c>.</summary>
    public string EndpointPathTemplate { get; set; } = "/ogc/services/{serviceId}/wms";

    /// <summary>Maximum allowed bytes for GetMap image payloads.</summary>
    public long MaxImageBytes { get; set; } = DefaultMaxImageBytes;

    /// <summary>Maximum allowed bytes for GetCapabilities and GetFeatureInfo responses.</summary>
    public long MaxMetadataBytes { get; set; } = DefaultMaxMetadataBytes;

    internal static void Validate(HonuaWmsClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua WMS");
        if (options.MaxImageBytes <= 0 || options.MaxMetadataBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua WMS size limits must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua WMS");
}
