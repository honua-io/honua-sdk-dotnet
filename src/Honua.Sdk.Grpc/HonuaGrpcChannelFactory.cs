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
        HonuaGrpcClientOptions.ValidateTransport(options.Transport);
        HonuaGrpcClientSupport.ValidateAuthenticationTransport(options, address);

        var channelOptions = new GrpcChannelOptions
        {
            UnsafeUseInsecureChannelCallCredentials =
                HonuaGrpcClientSupport.HasCredentials(options) && HonuaGrpcClientOptions.IsLocalDevelopmentHttp(address),
            ServiceConfig = serviceConfig,
            MaxReceiveMessageSize = options.MaxReceiveMessageSize,
            HttpHandler = CreateHttpHandler(options, address),
            DisposeHttpClient = options.PrimaryHttpMessageHandlerFactory is null,
        };
        if (ResolveTransport(options.Transport, address) is HonuaGrpcTransport.GrpcWeb && !IsHttps(address))
        {
            channelOptions.HttpVersion = System.Net.HttpVersion.Version11;
            channelOptions.HttpVersionPolicy = HttpVersionPolicy.RequestVersionExact;
        }

        return GrpcChannel.ForAddress(address, channelOptions);
    }

    public static HonuaGrpcTransport ResolveTransport(HonuaGrpcTransport requested, Uri address)
    {
        if (requested is not HonuaGrpcTransport.Automatic)
        {
            return requested;
        }

        return IsHttps(address)
            ? HonuaGrpcTransport.GrpcWeb
            : HonuaGrpcTransport.Native;
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Each wrapping handler disposes its inner handler; the channel disposes SDK-created handlers (DisposeHttpClient).")]
    private static HttpMessageHandler CreateHttpHandler(HonuaGrpcClientOptions options, Uri address)
    {
        var handler = HonuaHttpHandlerDefaults.CreatePrimaryHandler(
            () => options.PrimaryHttpMessageHandlerFactory?.Invoke() ?? CreateDefaultInnerHandler());
        if (ResolveTransport(options.Transport, address) is HonuaGrpcTransport.GrpcWeb)
        {
            handler = new GrpcWebHandler(GrpcWebMode.GrpcWeb) { InnerHandler = handler };
        }

        handler = new GrpcHttpErrorHandler { InnerHandler = handler };
        var basePath = address.AbsolutePath.TrimEnd('/');
        return basePath.Length == 0
            ? handler
            : new GrpcBasePathHandler(basePath) { InnerHandler = handler };
    }

    private static HttpMessageHandler CreateDefaultInnerHandler()
    {
        var handler = HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        if (handler is SocketsHttpHandler socketsHandler)
        {
            socketsHandler.EnableMultipleHttp2Connections = true;
        }

        return handler;
    }

    private static bool IsHttps(Uri address)
        => string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
}
