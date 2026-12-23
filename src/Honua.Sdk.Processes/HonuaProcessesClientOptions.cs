// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Processes;

/// <summary>
/// Configuration options for the Honua OGC API Processes client.
/// </summary>
public sealed class HonuaProcessesClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Largest raw process result that the client downloads, in bytes. The default is 64 MiB.</summary>
    public long MaxRawResultBytes { get; set; } = BoundedHttpContentReader.DefaultMaxResponseBytes;

    internal static void ValidateSizeLimits(HonuaProcessesClientOptions options)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateSizeLimit(options.MaxRawResultBytes, nameof(MaxRawResultBytes));

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Processes");

    internal static void ValidateTimeout(TimeSpan timeout)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua Processes");

    internal static bool RequiresHttpsForAuthentication(Uri? uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.RequiresHttpsForAuthentication(uri);

    internal static bool IsLocalDevelopmentHttp(Uri uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.IsLocalDevelopmentHttp(uri);
}
