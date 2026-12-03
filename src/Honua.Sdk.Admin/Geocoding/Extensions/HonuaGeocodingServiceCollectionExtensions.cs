// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Data-plane dependency injection helpers for <see cref="IHonuaGeocodingClient"/> without admin options.</summary>
public static class HonuaGeocodingServiceCollectionExtensions
{
    private const string ClientName = nameof(HonuaGeocodingClientOptions);

    /// <summary>Registers <see cref="IHonuaGeocodingClient"/> and <see cref="IHonuaBatchGeocodingClient"/> using data-plane options.</summary>
    public static IServiceCollection AddHonuaGeocodingClient(
        this IServiceCollection services,
        Action<HonuaGeocodingClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(
            services,
            configure,
            HonuaGeocodingClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaGeocodingClientOptions>(services, nameof(IHonuaGeocodingClient));

        var httpBuilder = services.AddHttpClient(ClientName, (sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaGeocodingClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaGeocodingClientOptions>(
            sp.GetRequiredService<IOptions<HonuaGeocodingClientOptions>>().Value,
            "geocoding",
            HonuaGeocodingClientOptions.ValidateBaseAddress));

        httpBuilder.AddTypedClient<IHonuaGeocodingClient>((httpClient, sp) =>
            new HonuaGeocodingClient(httpClient, sp.GetRequiredService<IOptions<HonuaGeocodingClientOptions>>().Value.LocatorName));
        httpBuilder.AddTypedClient<IHonuaBatchGeocodingClient>((httpClient, sp) =>
            new HonuaGeocodingClient(httpClient, sp.GetRequiredService<IOptions<HonuaGeocodingClientOptions>>().Value.LocatorName));

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaGeocodingClientOptions>(snapshot);
        return services;
    }

    /// <summary>Registers <see cref="IHonuaGeocodingClient"/> targeting <paramref name="baseAddress"/> using data-plane options.</summary>
    public static IServiceCollection AddHonuaGeocodingClient(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeocodingClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaGeocodingClient(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers <see cref="IHonuaGeocodingClient"/> configured from an <see cref="IConfigurationSection"/> using data-plane options.</summary>
    public static IServiceCollection AddHonuaGeocodingClient(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeocodingClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaGeocodingClient(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            var locatorName = configurationSection[nameof(HonuaGeocodingClientOptions.LocatorName)];
            if (!string.IsNullOrWhiteSpace(locatorName))
            {
                options.LocatorName = locatorName.Trim();
            }

            configure?.Invoke(options);
        });
    }
}
