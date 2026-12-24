// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Grpc;

/// <summary>
/// Configuration options for the Honua gRPC client.
/// </summary>
public sealed class HonuaGrpcClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    private const int ServerDefaultMaxMessageSize = 16 * 1024 * 1024;

    /// <summary>
    /// Enables gRPC compression negotiation for responses.
    /// </summary>
    public bool EnableCompressionNegotiation { get; set; } = true;

    /// <summary>
    /// Accepted gRPC compression algorithms advertised to the server.
    /// </summary>
    public string AcceptedCompressionEncodings { get; set; } = "gzip,identity";

    /// <summary>Wire transport (default <see cref="HonuaGrpcTransport.Automatic"/>: gRPC-Web for HTTPS addresses, native gRPC for HTTP addresses).</summary>
    public HonuaGrpcTransport Transport { get; set; } = HonuaGrpcTransport.Automatic;

    /// <summary>Largest response message accepted, in bytes (default 16 MiB, the server's default send limit); <c>null</c> removes the limit.</summary>
    public int? MaxReceiveMessageSize { get; set; } = ServerDefaultMaxMessageSize;

    /// <summary>Origins other than the one of <c>BaseAddress</c> that may serve scene tiles and so receive the credentials of this client.</summary>
    public IReadOnlyCollection<Uri> AllowedTileOrigins { get; set; } = [];

    internal void RequireTileOrigin(Uri target)
    {
        if (!AllowedTileOrigins.Append(BaseAddress).Any(origin => IsOriginOf(origin, target)))
        {
            throw new Honua.Sdk.Abstractions.HonuaConfigurationException(
                $"The scene names the tile server {target.GetLeftPart(UriPartial.Authority)}, which is not the configured server. " +
                $"Add it to {nameof(HonuaGrpcClientOptions)}.{nameof(AllowedTileOrigins)} to send it the credentials of this client.");
        }
    }

    private static bool IsOriginOf(Uri? origin, Uri target)
        => origin is { IsAbsoluteUri: true }
            && Uri.Compare(origin, target, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;

    internal static HonuaGrpcTransport ParseTransport(string value)
    {
        if (Enum.TryParse<HonuaGrpcTransport>(value, ignoreCase: true, out var transport) && Enum.IsDefined(transport))
        {
            return transport;
        }

        throw InvalidTransport();
    }

    internal static void ValidateTransport(HonuaGrpcTransport transport)
    {
        if (!Enum.IsDefined(transport))
        {
            throw InvalidTransport();
        }
    }

    private static Honua.Sdk.Abstractions.HonuaConfigurationException InvalidTransport()
        => new("Honua gRPC Transport must be Automatic, Native or GrpcWeb.");

    internal static void ValidateMaxReceiveMessageSize(int? maxReceiveMessageSize)
    {
        if (maxReceiveMessageSize is <= 0)
        {
            throw new Honua.Sdk.Abstractions.HonuaConfigurationException(
                "Honua gRPC MaxReceiveMessageSize must be positive, or null for no limit.");
        }
    }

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
