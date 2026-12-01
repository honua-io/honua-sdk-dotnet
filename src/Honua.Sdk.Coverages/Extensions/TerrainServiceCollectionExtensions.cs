// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages.Extensions;

/// <summary>Dependency injection registration extensions for the Honua Terrain client.</summary>
public static class TerrainServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaTerrainClient"/> and <see cref="HonuaTerrainClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaTerrain(
        this IServiceCollection services,
        Action<HonuaTerrainClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(
            services,
            configure,
            HonuaTerrainClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaTerrainClientOptions>(services, nameof(IHonuaTerrainClient));

        var httpBuilder = services.AddHttpClient<HonuaTerrainClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaTerrainClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaTerrainClientOptions>(
            sp.GetRequiredService<IOptions<HonuaTerrainClientOptions>>().Value,
            "terrain",
            HonuaTerrainClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaTerrainClient>(sp => sp.GetRequiredService<HonuaTerrainClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaTerrainClientOptions>(snapshot);
        return services;
    }
}
