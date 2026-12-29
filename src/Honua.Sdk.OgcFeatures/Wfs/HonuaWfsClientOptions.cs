// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.OgcFeatures.Wfs;

/// <summary>
/// Configuration options for the Honua WFS client.
/// </summary>
public sealed class HonuaWfsClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Largest page of features that the client reads into memory, in bytes. The default is 64 MiB.</summary>
    public long MaxResponseBytes { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    internal static void ValidateSizeLimits(HonuaWfsClientOptions options)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxResponseBytes, nameof(MaxResponseBytes));

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua WFS");

    internal static void ValidateTimeout(TimeSpan timeout)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua WFS");

    internal static bool RequiresHttpsForAuthentication(Uri? uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.RequiresHttpsForAuthentication(uri);

    internal static bool IsLocalDevelopmentHttp(Uri uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.IsLocalDevelopmentHttp(uri);
}
