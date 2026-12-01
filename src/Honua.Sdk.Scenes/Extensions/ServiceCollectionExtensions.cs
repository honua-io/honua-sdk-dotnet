// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Scenes.Extensions;

/// <summary>
/// Extension methods for registering Honua scene clients with dependency injection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Honua scene metadata client with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; primary HTTP handler and resilience pipeline configuration are derived from
    /// that snapshot.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaScenes(
        this IServiceCollection services,
        Action<HonuaSceneClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, static o => { HonuaSceneClientOptions.ValidateBaseAddress(o.BaseAddress);
        HonuaSceneClientOptions.ValidateTimeout(o.Timeout); });
        HonuaOptionsRegistration.RegisterOrigin<HonuaSceneClientOptions>(services, nameof(IHonuaSceneClient));
        var httpBuilder = services.AddHttpClient<HonuaSceneClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaSceneClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaSceneClientOptions>(sp.GetRequiredService<IOptions<HonuaSceneClientOptions>>().Value, "scenes", HonuaSceneClientOptions.ValidateBaseAddress));
        services.AddTransient<IHonuaSceneClient>(sp => sp.GetRequiredService<HonuaSceneClient>());

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaSceneClientOptions>(snapshot);

        return services;
    }
}
