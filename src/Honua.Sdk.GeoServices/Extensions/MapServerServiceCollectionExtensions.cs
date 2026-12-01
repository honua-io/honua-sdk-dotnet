// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.GeoServices.Extensions;

/// <summary>Dependency injection registration extensions for the Honua MapServer client.</summary>
public static class MapServerServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaMapServerClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaMapServer(
        this IServiceCollection services,
        Action<HonuaMapServerClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, HonuaMapServerClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaMapServerClientOptions>(services, nameof(IHonuaMapServerClient));
        var httpBuilder = services.AddHttpClient<HonuaMapServerClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaMapServerClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaMapServerClientOptions>(
            sp.GetRequiredService<IOptions<HonuaMapServerClientOptions>>().Value,
            "mapserver",
            HonuaMapServerClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaMapServerClient>(sp => sp.GetRequiredService<HonuaMapServerClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaMapServerClientOptions>(snapshot);
        return services;
    }
}
