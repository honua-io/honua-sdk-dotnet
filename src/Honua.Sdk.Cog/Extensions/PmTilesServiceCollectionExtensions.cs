// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog.Extensions;

/// <summary>Dependency injection registration extensions for the Honua PMTiles client.</summary>
public static class PmTilesServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaPmTilesClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaPmTiles(
        this IServiceCollection services,
        Action<HonuaPmTilesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, HonuaPmTilesClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaPmTilesClientOptions>(services, nameof(IHonuaPmTilesClient));
        var httpBuilder = services.AddHttpClient<HonuaPmTilesClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaPmTilesClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaPmTilesClientOptions>(
            sp.GetRequiredService<IOptions<HonuaPmTilesClientOptions>>().Value,
            "pmtiles",
            HonuaPmTilesClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaPmTilesClient>(sp => sp.GetRequiredService<HonuaPmTilesClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaPmTilesClientOptions>(snapshot);
        return services;
    }
}
