// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaCog clients.</summary>
public static class HonuaCogServiceCollectionExtensions
{
    /// <summary>Registers the Honua COG client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaCog(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaCogClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaCog(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua COG client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaCog(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaCogClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaCog(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaCogClientOptions.MaxTileBytes), value => options.MaxTileBytes = value);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Zarr client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaZarr(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaZarrClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaZarr(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Zarr client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaZarr(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaZarrClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaZarr(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadInt(configurationSection, nameof(HonuaZarrClientOptions.MaxMetadataBytes), value => options.MaxMetadataBytes = value);
            HonuaOptionsRegistration.TryReadInt(configurationSection, nameof(HonuaZarrClientOptions.MaxChunkBytes), value => options.MaxChunkBytes = value);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua PMTiles client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPmTiles(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaPmTilesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaPmTiles(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua PMTiles client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPmTiles(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaPmTilesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaPmTiles(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaPmTilesClientOptions.PmTilesApiPath), value => options.PmTilesApiPath = value);
            HonuaOptionsRegistration.TryReadInt(configurationSection, nameof(HonuaPmTilesClientOptions.MaxDirectoryBytes), value => options.MaxDirectoryBytes = value);
            HonuaOptionsRegistration.TryReadInt(configurationSection, nameof(HonuaPmTilesClientOptions.MaxTileBytes), value => options.MaxTileBytes = value);
            HonuaOptionsRegistration.TryReadInt(configurationSection, nameof(HonuaPmTilesClientOptions.MaxLeafDirectoryDepth), value => options.MaxLeafDirectoryDepth = value);
            HonuaOptionsRegistration.TryReadInt(configurationSection, nameof(HonuaPmTilesClientOptions.MaxCachedArchives), value => options.MaxCachedArchives = value);
            configure?.Invoke(options);
        });
    }
}
