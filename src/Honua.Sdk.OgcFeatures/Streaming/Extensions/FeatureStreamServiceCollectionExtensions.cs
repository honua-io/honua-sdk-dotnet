// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.OgcFeatures.Streaming.Extensions;

/// <summary>Extension methods for registering the Honua real-time feature stream client with DI.</summary>
public static class FeatureStreamServiceCollectionExtensions
{
    /// <summary>Registers the Honua WebSocket feature stream client and options with the DI container.</summary>
    public static IServiceCollection AddHonuaFeatureStream(
        this IServiceCollection services,
        Action<HonuaFeatureStreamClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        _ = HonuaOptionsRegistration.CaptureAndRegister(
            services,
            configure,
            HonuaFeatureStreamClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaFeatureStreamClientOptions>(
            services,
            nameof(IHonuaFeatureStreamClient));

        services.AddTransient<HonuaFeatureStreamClient>();
        services.AddTransient<IHonuaFeatureStreamClient>(sp => sp.GetRequiredService<HonuaFeatureStreamClient>());

        return services;
    }
}
