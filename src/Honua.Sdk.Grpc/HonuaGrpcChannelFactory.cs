// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Grpc.Net.Client;
using Grpc.Net.Client.Configuration;
using Grpc.Net.Client.Web;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Grpc;

internal static class HonuaGrpcChannelFactory
{
    public static GrpcChannel Create(HonuaGrpcClientOptions options, ServiceConfig serviceConfig)
    {
        var address = HonuaGrpcClientOptions.ParseAndValidateAddress(options);
        HonuaGrpcClientOptions.ValidateTimeout(options.Timeout);
        HonuaGrpcClientOptions.ValidateMaxReceiveMessageSize(options.MaxReceiveMessageSize);
        HonuaGrpcClientSupport.ValidateAuthenticationTransport(options, address);

        return GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            UnsafeUseInsecureChannelCallCredentials =
                HonuaGrpcClientSupport.HasCredentials(options) && HonuaGrpcClientOptions.IsLocalDevelopmentHttp(address),
            ServiceConfig = serviceConfig,
            MaxReceiveMessageSize = options.MaxReceiveMessageSize,
            HttpHandler = CreateHttpHandler(options, address),
        });
    }

    public static HonuaGrpcTransport ResolveTransport(HonuaGrpcTransport requested, Uri address)
    {
        if (requested is not HonuaGrpcTransport.Automatic)
        {
            return requested;
        }

        return string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            ? HonuaGrpcTransport.GrpcWeb
            : HonuaGrpcTransport.Native;
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "The returned GrpcWebHandler owns its inner handler and the channel owns the GrpcWebHandler.")]
    private static HttpMessageHandler? CreateHttpHandler(HonuaGrpcClientOptions options, Uri address)
    {
        var primaryHandler = options.PrimaryHttpMessageHandlerFactory?.Invoke();
        if (ResolveTransport(options.Transport, address) is not HonuaGrpcTransport.GrpcWeb)
        {
            return primaryHandler;
        }

        return new GrpcWebHandler(GrpcWebMode.GrpcWeb)
        {
            InnerHandler = primaryHandler ?? HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler(),
        };
    }
}
