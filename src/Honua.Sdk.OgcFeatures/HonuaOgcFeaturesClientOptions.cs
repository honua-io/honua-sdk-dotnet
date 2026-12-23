// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.OgcFeatures;

/// <summary>
/// Configuration options for the OGC API Features client.
/// </summary>
public sealed class HonuaOgcFeaturesClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Largest tile that the OGC API Tiles client downloads, in bytes. The default is 64 MiB.</summary>
    public long MaxTileBytes { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    /// <summary>Largest answer to a read, such as a page of features, that the OGC API Features client keeps in memory, in bytes. The default is 64 MiB.</summary>
    public long MaxResponseBytes { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    internal static void ValidateSizeLimits(HonuaOgcFeaturesClientOptions options)
    {
        Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxTileBytes, nameof(MaxTileBytes));
        Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxResponseBytes, nameof(MaxResponseBytes));
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua OGC Features");

    internal static void ValidateTimeout(TimeSpan timeout)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua OGC Features");

    internal static bool RequiresHttpsForAuthentication(Uri? uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.RequiresHttpsForAuthentication(uri);

    internal static bool IsLocalDevelopmentHttp(Uri uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.IsLocalDevelopmentHttp(uri);
}
