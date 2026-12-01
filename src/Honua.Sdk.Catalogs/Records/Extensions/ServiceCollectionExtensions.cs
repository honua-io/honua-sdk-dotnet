// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Catalogs.Records.Extensions;

/// <summary>
/// Extension methods for registering Honua OGC API Records clients with dependency injection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Honua OGC API Records client with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; primary HTTP handler and resilience pipeline configuration are derived from
    /// that snapshot.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaOgcRecords(
        this IServiceCollection services,
        Action<HonuaOgcRecordsClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, static o => { HonuaOgcRecordsClientOptions.ValidateBaseAddress(o.BaseAddress);
        HonuaOgcRecordsClientOptions.ValidateTimeout(o.Timeout); });
        var httpBuilder = services.AddHttpClient<HonuaOgcRecordsClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaOgcRecordsClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaOgcRecordsClientOptions>(sp.GetRequiredService<IOptions<HonuaOgcRecordsClientOptions>>().Value, "ogc-records", HonuaOgcRecordsClientOptions.ValidateBaseAddress));
        services.AddTransient<IHonuaOgcRecordsClient>(sp => sp.GetRequiredService<HonuaOgcRecordsClient>());

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaOgcRecordsClientOptions>(snapshot);

        return services;
    }
}
