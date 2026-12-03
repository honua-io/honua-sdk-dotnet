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

    /// <summary>Default maximum pages fetched during auto-pagination.</summary>
    public const int DefaultMaxAutoPages = 100;

    /// <summary>Route path prefix for the OData v4 service root.</summary>
    public string BasePath { get; set; } = DefaultBasePath;

    /// <summary>Maximum allowed response size in bytes.</summary>
    public long MaxResponseBytes { get; set; } = DefaultMaxResponseBytes;

    /// <summary>Maximum number of pages returned by <see cref="IHonuaODataClient.QueryPagesAsync"/>.</summary>
    public int MaxAutoPages { get; set; } = DefaultMaxAutoPages;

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
