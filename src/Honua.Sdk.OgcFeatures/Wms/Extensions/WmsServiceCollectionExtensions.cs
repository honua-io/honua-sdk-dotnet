// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Wms.Extensions;

/// <summary>Dependency injection registration extensions for the Honua WMS client.</summary>
public static class WmsServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaWmsClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaWms(
        this IServiceCollection services,
        Action<HonuaWmsClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, HonuaWmsClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaWmsClientOptions>(services, nameof(IHonuaWmsClient));
        var httpBuilder = services.AddHttpClient<HonuaWmsClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaWmsClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaWmsClientOptions>(
            sp.GetRequiredService<IOptions<HonuaWmsClientOptions>>().Value,
            "wms",
            HonuaWmsClientOptions.ValidateBaseAddress));

        services.AddTransient<IHonuaWmsClient>(sp => sp.GetRequiredService<HonuaWmsClient>());
        httpBuilder.ConfigureHonuaRestHttpClient<HonuaWmsClientOptions>(snapshot);
        return services;
    }
}
