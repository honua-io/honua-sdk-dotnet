// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc.Extensions;

/// <summary>Extension methods for registering Honua gRPC clients with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers Honua gRPC feature and process clients sharing a single singleton <c>GrpcChannel</c> with options validated on start.</summary>
    public static IServiceCollection AddHonuaGrpc(
        this IServiceCollection services,
        Action<HonuaGrpcClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        HonuaOptionsRegistration.CaptureAndRegister(services, configure, ValidateOptions);
        HonuaOptionsRegistration.RegisterOrigin<HonuaGrpcClientOptions>(services, nameof(IHonuaGrpcClient));
        HonuaOptionsRegistration.RegisterOrigin<HonuaGrpcClientOptions>(services, nameof(IHonuaFeatureQueryClient));

        services.TryAddSingleton<HonuaSharedGrpcChannel>();
        services.AddSingleton(sp =>
            new HonuaGrpcClient(sp.GetRequiredService<HonuaSharedGrpcChannel>()));
        services.AddSingleton<IHonuaGrpcClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddSingleton<IHonuaGrpcFeatureClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddSingleton<IFeatureReplicaPageClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddSingleton<IHonuaProcessGrpcClient>(sp =>
            new HonuaProcessGrpcClient(sp.GetRequiredService<HonuaSharedGrpcChannel>()));
        services.AddSingleton<IHonuaSceneGrpcClient>(sp =>
            new HonuaSceneGrpcClient(sp.GetRequiredService<HonuaSharedGrpcChannel>()));
        RegisterFeatureInterfaces(services);
        return services;
    }

    private static void ValidateOptions(HonuaGrpcClientOptions options)
    {
        HonuaGrpcClientOptions.ParseAndValidateAddress(options);
        HonuaGrpcClientOptions.ValidateTimeout(options.Timeout);
        HonuaGrpcClientOptions.ValidateMaxReceiveMessageSize(options.MaxReceiveMessageSize);
        HonuaGrpcClientOptions.ValidateTransport(options.Transport);
    }

    private static void RegisterFeatureInterfaces(IServiceCollection services)
    {
        services.AddSingleton<IHonuaFeatureQueryClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddKeyedSingleton<IHonuaFeatureQueryClient>(
            FeatureProtocolIds.Grpc,
            (sp, _) => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddSingleton<IHonuaFeatureEditClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddKeyedSingleton<IHonuaFeatureEditClient>(
            FeatureProtocolIds.Grpc,
            (sp, _) => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddSingleton<IHonuaFeatureDescriptorClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddKeyedSingleton<IHonuaFeatureDescriptorClient>(
            FeatureProtocolIds.Grpc,
            (sp, _) => sp.GetRequiredService<HonuaGrpcClient>());
        services.AddSingleton<IHonuaFeatureAttachmentClient>(sp => sp.GetRequiredService<HonuaGrpcClient>());
    }
}
