// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.OData;

/// <summary>Configuration options for <see cref="HonuaODataClient"/>.</summary>
public sealed class HonuaODataClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum bytes accepted for an OData response body (32 MiB).</summary>
    public const long DefaultMaxResponseBytes = 32L * 1024 * 1024;

    /// <summary>Default OData service root path prefix (<c>/odata</c>).</summary>
    public const string DefaultBasePath = "/odata";

    /// <summary>Path of the OData v4 service root below the path of the base address.</summary>
    public string BasePath { get; set; } = DefaultBasePath;

    /// <summary>Maximum allowed response size in bytes.</summary>
    public long MaxResponseBytes { get; set; } = DefaultMaxResponseBytes;

    /// <summary>Number of pages <see cref="IHonuaODataClient.QueryPagesAsync"/> reads at most; every page when null.</summary>
    public int? MaxAutoPages { get; set; }

    internal static void Validate(HonuaODataClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua OData");
        if (options.MaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua OData MaxResponseBytes must be positive.");
        }

        if (options.MaxAutoPages <= 0)
        {
            throw new HonuaConfigurationException("Honua OData MaxAutoPages must be positive.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua OData");
}
