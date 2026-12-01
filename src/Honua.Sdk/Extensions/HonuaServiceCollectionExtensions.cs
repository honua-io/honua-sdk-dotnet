// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk;
using Honua.Sdk.Extensions;
using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.Extensions;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection entrypoints returning composable <see cref="IHonuaBuilder"/> instances.</summary>
public static class HonuaServiceCollectionExtensions
{
    /// <summary>Registers enabled Honua SDK clients and returns a composable <see cref="IHonuaBuilder"/>.</summary>
    public static IHonuaBuilder AddHonuaClient(
        this IServiceCollection services,
        Action<HonuaSdkOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = new HonuaSdkOptions();
        configure(snapshot);
        Honua.Sdk.ServiceCollectionExtensions.RegisterModules(services, snapshot);
        return new HonuaBuilder(services, snapshot);
    }

    /// <summary>Registers enabled Honua SDK clients targeting <paramref name="baseAddress"/> and returns a composable <see cref="IHonuaBuilder"/>.</summary>
    public static IHonuaBuilder AddHonuaClient(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaSdkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaClient(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers enabled Honua SDK clients bound from <paramref name="configurationSection"/> and returns a composable <see cref="IHonuaBuilder"/>.</summary>
    public static IHonuaBuilder AddHonuaClient(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaSdkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configurationSection);

        var snapshot = new HonuaSdkOptions();
        HonuaSdkConfigurationBinder.Bind(configurationSection, snapshot);
        configure?.Invoke(snapshot);
        Honua.Sdk.ServiceCollectionExtensions.RegisterModules(services, snapshot);
        return new HonuaBuilder(services, snapshot);
    }

    /// <summary>Registers the Honua StaticMap client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaStaticMap(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaStaticMap(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua StaticMap client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaStaticMap(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaStaticMap(options => BindGeoServicesSection(configurationSection, options, configure));
    }

    /// <summary>Registers the Honua PrintingTools client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPrinting(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaPrinting(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua PrintingTools client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPrinting(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaPrinting(options => BindGeoServicesSection(configurationSection, options, configure));
    }

    private static void BindGeoServicesSection(
        IConfigurationSection configurationSection,
        HonuaGeoServicesClientOptions options,
        Action<HonuaGeoServicesClientOptions>? configure)
    {
        var shared = new HonuaSdkOptions();
        HonuaSdkConfigurationBinder.Bind(configurationSection, shared);
        HonuaSdkOptionsApplier.Apply(options, shared);
        configure?.Invoke(options);
    }
}
