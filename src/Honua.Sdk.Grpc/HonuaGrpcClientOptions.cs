// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Grpc;

/// <summary>
/// Configuration options for the Honua gRPC client.
/// </summary>
public sealed class HonuaGrpcClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>
    /// Enables gRPC compression negotiation for responses.
    /// </summary>
    public bool EnableCompressionNegotiation { get; set; } = true;

    /// <summary>
    /// Accepted gRPC compression algorithms advertised to the server.
    /// </summary>
    public string AcceptedCompressionEncodings { get; set; } = "gzip,identity";

    internal static Uri ParseAndValidateAddress(HonuaGrpcClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.BaseAddress is not { } baseAddress)
        {
            throw new Honua.Sdk.Abstractions.HonuaConfigurationException(
                "Honua gRPC address must be configured. Set HonuaGrpcClientOptions.BaseAddress " +
                "to your Honua server's URL.");
        }

        return ValidateUri(baseAddress);
    }

    private static Uri ValidateUri(Uri uri)
    {
        if (!uri.IsAbsoluteUri)
        {
            throw new Honua.Sdk.Abstractions.HonuaConfigurationException("Honua gRPC address must be an absolute URI.");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new Honua.Sdk.Abstractions.HonuaConfigurationException("Honua gRPC address must use HTTP or HTTPS.");
        }

        return uri;
    }

    internal static void ValidateTimeout(TimeSpan timeout)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua gRPC");

    internal static bool RequiresHttpsForAuthentication(Uri? uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.RequiresHttpsForAuthentication(uri);

    internal static bool IsLocalDevelopmentHttp(Uri uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.IsLocalDevelopmentHttp(uri);
}
