// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.SensorThings;

/// <summary>Configuration options for <see cref="HonuaSensorThingsClient"/>.</summary>
public sealed class HonuaSensorThingsClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default OGC SensorThings API v1.1 path prefix (<c>/sta/v1.1</c>).</summary>
    public const string DefaultBasePath = "/sta/v1.1";

    /// <summary>Default maximum allowed response body size in bytes (32 MiB).</summary>
    public const long DefaultMaxResponseBytes = 32L * 1024 * 1024;

    /// <summary>Base path where OGC SensorThings API v1.1 endpoints are mounted.</summary>
    public string BasePath { get; set; } = DefaultBasePath;

    /// <summary>Maximum allowed response body size in bytes.</summary>
    public long MaxResponseBytes { get; set; } = DefaultMaxResponseBytes;

    internal static void Validate(HonuaSensorThingsClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua SensorThings API");
        if (options.MaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua SensorThings API MaxResponseBytes must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua SensorThings API");
}
