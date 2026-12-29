// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog;

/// <summary>Configuration options for the Honua Cloud-Optimized GeoTIFF (COG) client.</summary>
public sealed class HonuaCogClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Server-relative base path for managed cloud raster tile routes, defaulting to <c>/api/v1/cloud-rasters</c>.</summary>
    public string CloudRastersApiPath { get; set; } = "/api/v1/cloud-rasters";

    /// <summary>Default transfer limits applied to direct Range sessions opened from this client.</summary>
    public HonuaCogTransferLimits TransferLimits { get; set; } = new();

    /// <summary>Largest managed tile that the client downloads, in bytes. The default is 64 MiB.</summary>
    public long MaxTileBytes { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    internal static void Validate(HonuaCogClientOptions options)
    {
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua COG");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua COG");
        HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxTileBytes, nameof(MaxTileBytes));
        ArgumentNullException.ThrowIfNull(options.TransferLimits);
        options.TransferLimits.Validate();
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua COG");
}
