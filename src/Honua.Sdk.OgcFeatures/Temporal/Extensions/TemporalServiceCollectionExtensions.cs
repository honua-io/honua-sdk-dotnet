// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Temporal.Extensions;

/// <summary>Extension methods for registering the Honua temporal history client with DI.</summary>
public static class TemporalServiceCollectionExtensions
{
    /// <summary>Registers the Honua temporal history HTTP client and options with the DI container.</summary>
    public static IServiceCollection AddHonuaTemporal(
        this IServiceCollection services,
        Action<HonuaTemporalClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, ValidateOptions);
        HonuaOptionsRegistration.RegisterOrigin<HonuaTemporalClientOptions>(services, nameof(IHonuaTemporalClient));

        var httpBuilder = services.AddHttpClient<HonuaTemporalClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaTemporalClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaTemporalClientOptions>(sp.GetRequiredService<IOptions<HonuaTemporalClientOptions>>().Value, "temporal", HonuaTemporalClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaTemporalClient>(sp => sp.GetRequiredService<HonuaTemporalClient>());
        httpBuilder.ConfigureHonuaRestHttpClient(snapshot);

        return services;
    }

    private static void ValidateOptions(HonuaTemporalClientOptions options)
    {
        HonuaTemporalClientOptions.ValidateBaseAddress(options.BaseAddress);
        HonuaTemporalClientOptions.ValidateTimeout(options.Timeout);
    }
}
