// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.ConsoleShare;
using Honua.Sdk.ConsoleShare.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaConsoleShare clients.</summary>
public static class HonuaConsoleShareServiceCollectionExtensions
{
    /// <summary>Registers the Honua Console Share client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaConsoleShare(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaConsoleShareClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaConsoleShare(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Console Share client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaConsoleShare(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaConsoleShareClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaConsoleShare(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Console Share export client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaConsoleShareExport(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaConsoleShareClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaConsoleShareExport(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Console Share export client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaConsoleShareExport(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaConsoleShareClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaConsoleShareExport(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Console Share open-data client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaConsoleShareOpenData(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaConsoleShareClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaConsoleShareOpenData(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Console Share open-data client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaConsoleShareOpenData(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaConsoleShareClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaConsoleShareOpenData(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }
}
