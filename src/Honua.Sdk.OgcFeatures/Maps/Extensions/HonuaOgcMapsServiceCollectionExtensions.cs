// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Internal.Http;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.Maps.Extensions;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for the Honua OGC API Maps client.</summary>
public static class HonuaOgcMapsServiceCollectionExtensions
{
    /// <summary>Registers the Honua OGC API Maps client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcMaps(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaOgcMapsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaOgcMaps(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API Maps client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOgcMaps(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaOgcMapsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaOgcMaps(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            BindMapsOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void BindMapsOptions(IConfigurationSection section, HonuaOgcMapsClientOptions options)
    {
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaOgcMapsClientOptions.BasePath), value => options.BasePath = value);
        HonuaOptionsRegistration.TryReadLong(section, nameof(HonuaOgcMapsClientOptions.MaxImageBytes), value => options.MaxImageBytes = value);
        HonuaOptionsRegistration.TryReadLong(section, nameof(HonuaOgcMapsClientOptions.MaxMetadataBytes), value => options.MaxMetadataBytes = value);
    }
}
