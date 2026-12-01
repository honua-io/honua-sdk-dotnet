// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaOgcFeatures clients.</summary>
public static class HonuaOgcFeaturesServiceCollectionExtensions
{
    /// <summary>Registers the Honua OGC API Features client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcFeatures(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaOgcFeaturesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaOgcFeatures(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API Features client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcFeatures(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaOgcFeaturesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaOgcFeatures(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API Tiles client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcTiles(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaOgcFeaturesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaOgcTiles(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API Tiles client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcTiles(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaOgcFeaturesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaOgcTiles(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WFS 2.0 client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWfs(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaWfsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaWfs(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WFS 2.0 client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWfs(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaWfsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaWfs(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void BindConfiguration(IConfigurationSection section, HonuaOgcFeaturesClientOptions options)
    {
        var auth = HonuaOptionsRegistration.BindBaseOptions(section, options);
        if (auth.ApiKey is not null) { options.ApiKey = auth.ApiKey; }
        if (auth.BearerToken is not null) { options.BearerToken = auth.BearerToken; }
        if (auth.AuthenticationAudience is not null) { options.AuthenticationAudience = auth.AuthenticationAudience; }
        if (auth.AuthenticationScopes is not null) { options.AuthenticationScopes = auth.AuthenticationScopes; }
    }

    private static void BindConfiguration(IConfigurationSection section, HonuaWfsClientOptions options)
    {
        var auth = HonuaOptionsRegistration.BindBaseOptions(section, options);
        if (auth.ApiKey is not null) { options.ApiKey = auth.ApiKey; }
        if (auth.BearerToken is not null) { options.BearerToken = auth.BearerToken; }
        if (auth.AuthenticationAudience is not null) { options.AuthenticationAudience = auth.AuthenticationAudience; }
        if (auth.AuthenticationScopes is not null) { options.AuthenticationScopes = auth.AuthenticationScopes; }
    }
}
