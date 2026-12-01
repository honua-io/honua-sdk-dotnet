// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Wmts.Extensions;

/// <summary>Dependency injection registration extensions for the Honua WMTS client.</summary>
public static class WmtsServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaWmtsClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaWmts(
        this IServiceCollection services,
        Action<HonuaWmtsClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, HonuaWmtsClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaWmtsClientOptions>(services, nameof(IHonuaWmtsClient));
        var httpBuilder = services.AddHttpClient<HonuaWmtsClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaWmtsClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaWmtsClientOptions>(
            sp.GetRequiredService<IOptions<HonuaWmtsClientOptions>>().Value,
            "wmts",
            HonuaWmtsClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaWmtsClient>(sp => sp.GetRequiredService<HonuaWmtsClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaWmtsClientOptions>(snapshot);
        return services;
    }
}
