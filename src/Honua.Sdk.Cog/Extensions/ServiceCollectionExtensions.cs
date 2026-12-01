// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog.Extensions;

/// <summary>Dependency injection registration extensions for the Honua COG client.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaCogClient"/> and <see cref="IHonuaRasterDataClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaCog(
        this IServiceCollection services,
        Action<HonuaCogClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, static o => { HonuaCogClientOptions.Validate(o); });
        HonuaOptionsRegistration.RegisterOrigin<HonuaCogClientOptions>(services, nameof(IHonuaCogClient));
        var httpBuilder = services.AddHttpClient<HonuaCogClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaCogClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaCogClientOptions>(sp.GetRequiredService<IOptions<HonuaCogClientOptions>>().Value, "cog", HonuaCogClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaCogClient>(sp => sp.GetRequiredService<HonuaCogClient>());
        services.AddTransient<IHonuaRasterDataClient>(sp => sp.GetRequiredService<HonuaCogClient>());

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaCogClientOptions>(snapshot);

        return services;
    }
}
