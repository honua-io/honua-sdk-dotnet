// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Internal.Http;
using Honua.Sdk.OgcFeatures.SensorThings;
using Honua.Sdk.OgcFeatures.SensorThings.Extensions;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for the Honua SensorThings API v1.1 client.</summary>
public static class HonuaSensorThingsServiceCollectionExtensions
{
    /// <summary>Registers the Honua SensorThings API v1.1 client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaSensorThings(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaSensorThingsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaSensorThings(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua SensorThings API v1.1 client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaSensorThings(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaSensorThingsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaSensorThings(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaSensorThingsClientOptions.BasePath), value => options.BasePath = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaSensorThingsClientOptions.MaxResponseBytes), value => options.MaxResponseBytes = value);
            configure?.Invoke(options);
        });
    }
}
