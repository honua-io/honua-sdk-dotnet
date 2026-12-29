// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Honua.Sdk;

/// <summary>Umbrella extension methods that register Honua SDK clients enabled by <see cref="HonuaSdkOptions"/>.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers every Honua SDK client enabled on the supplied <see cref="HonuaSdkOptions"/> snapshot.</summary>
    public static IServiceCollection AddHonua(
        this IServiceCollection services,
        Action<HonuaSdkOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = new HonuaSdkOptions();
        configure(snapshot);

        return RegisterModules(services, snapshot);
    }

    /// <summary>Registers Honua SDK clients configured from an <see cref="IConfigurationSection"/> with optional programmatic overrides.</summary>
    public static IServiceCollection AddHonua(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaSdkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configurationSection);

        var snapshot = new HonuaSdkOptions();
        HonuaSdkConfigurationBinder.Bind(configurationSection, snapshot);
        configure?.Invoke(snapshot);

        return RegisterModules(services, snapshot);
    }

    internal static IServiceCollection RegisterModules(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (!HonuaModuleRegistry.RegisterEnabled(services, snapshot))
        {
            throw new HonuaConfigurationException(
                "Configure at least one Honua module via AddHonua(...) before resolving clients. " +
                $"Every Use* flag ({HonuaModuleRegistry.FormatAllFlagNames()}) is currently false.");
        }

        services.TryAddTransient<IHonuaSourceFactory, HonuaSourceFactory>();
        services.TryAddTransient<IHonuaClient, DiHonuaClient>();

        return services;
    }
}
