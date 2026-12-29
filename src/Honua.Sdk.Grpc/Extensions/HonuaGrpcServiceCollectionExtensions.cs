// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for Honua gRPC clients.</summary>
public static class HonuaGrpcServiceCollectionExtensions
{
    /// <summary>Registers Honua gRPC clients targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaGrpc(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGrpcClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaGrpc(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers Honua gRPC clients configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaGrpc(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGrpcClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaGrpc(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(
                configurationSection,
                nameof(HonuaGrpcClientOptions.Transport),
                value => options.Transport = HonuaGrpcClientOptions.ParseTransport(value));
            HonuaOptionsRegistration.TryReadInt(
                configurationSection,
                nameof(HonuaGrpcClientOptions.MaxReceiveMessageSize),
                value => options.MaxReceiveMessageSize = value);
            options.AllowedTileOrigins = HonuaOptionsRegistration.ReadUris(configurationSection, nameof(HonuaGrpcClientOptions.AllowedTileOrigins));
            configure?.Invoke(options);
        });
    }
}
