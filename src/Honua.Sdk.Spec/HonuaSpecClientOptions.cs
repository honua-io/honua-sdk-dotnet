// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Spec;

/// <summary>
/// Options for the Honua spec client.
/// </summary>
public sealed class HonuaSpecClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Largest artifact that the client downloads, in bytes. The default is 64 MiB.</summary>
    public long MaxArtifactBytes { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    /// <summary>Longest single event that the client reads from an apply stream, in characters. The default is 64 Mi.</summary>
    public long MaxEventLength { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    internal static void ValidateSizeLimits(HonuaSpecClientOptions options)
    {
        Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxArtifactBytes, nameof(MaxArtifactBytes));
        Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxEventLength, nameof(MaxEventLength));
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua spec");

    internal static void ValidateTimeout(TimeSpan timeout)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua spec");

    internal static bool RequiresHttpsForAuthentication(Uri? uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.RequiresHttpsForAuthentication(uri);

    internal static bool IsLocalDevelopmentHttp(Uri uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.IsLocalDevelopmentHttp(uri);
}
