// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Internal.Http;
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.Edr.Extensions;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for the Honua OGC API - EDR client.</summary>
public static class HonuaEdrServiceCollectionExtensions
{
    /// <summary>Registers the Honua OGC API - EDR client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaEdr(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaEdrClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaEdr(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API - EDR client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaEdr(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaEdrClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaEdr(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaEdrClientOptions.BasePath), value => options.BasePath = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaEdrClientOptions.MaxResponseBytes), value => options.MaxResponseBytes = value);
            configure?.Invoke(options);
        });
    }
}
