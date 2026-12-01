// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Records.Extensions;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaCatalogs clients.</summary>
public static class HonuaCatalogsServiceCollectionExtensions
{
    /// <summary>Registers the Honua OGC API Records client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcRecords(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaOgcRecordsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaOgcRecords(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API Records client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcRecords(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaOgcRecordsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaOgcRecords(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua STAC catalog client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaStac(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaStacClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaStac(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua STAC catalog client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaStac(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaStacClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaStac(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }
}
