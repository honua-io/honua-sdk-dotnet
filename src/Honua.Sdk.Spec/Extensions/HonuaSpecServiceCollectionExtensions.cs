// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Spec;
using Honua.Sdk.Spec.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaSpec clients.</summary>
public static class HonuaSpecServiceCollectionExtensions
{
    /// <summary>Registers the Honua Spec client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaSpec(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaSpecClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaSpec(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Spec client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaSpec(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaSpecClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaSpec(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaSpecClientOptions.MaxArtifactBytes), value => options.MaxArtifactBytes = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaSpecClientOptions.MaxEventLength), value => options.MaxEventLength = value);
            configure?.Invoke(options);
        });
    }
}
