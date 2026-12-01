// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Cog.Extensions;

/// <summary>Dependency injection registration extensions for the Honua Zarr client.</summary>
public static class ZarrServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaZarrClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaZarr(
        this IServiceCollection services,
        Action<HonuaZarrClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, HonuaZarrClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaZarrClientOptions>(services, nameof(IHonuaZarrClient));
        var httpBuilder = services.AddHttpClient<HonuaZarrClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaZarrClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaZarrClientOptions>(
            sp.GetRequiredService<IOptions<HonuaZarrClientOptions>>().Value,
            "zarr",
            HonuaZarrClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaZarrClient>(sp => sp.GetRequiredService<HonuaZarrClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaZarrClientOptions>(snapshot);
        return services;
    }
}
