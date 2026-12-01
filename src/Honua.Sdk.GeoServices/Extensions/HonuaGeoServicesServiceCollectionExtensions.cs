// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaGeoServices clients.</summary>
public static class HonuaGeoServicesServiceCollectionExtensions
{
    /// <summary>Registers the Honua FeatureServer client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaFeatureServer(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaFeatureServer(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua FeatureServer client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaFeatureServer(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaFeatureServer(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua NAServer routing client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaRouting(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaRouting(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua NAServer routing client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaRouting(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaRouting(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua ImageServer client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaImageServer(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaImageServer(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua ImageServer client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaImageServer(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaImageServer(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua GeometryServer client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaGeometryServer(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaGeometryServer(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua GeometryServer client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaGeometryServer(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaGeometryServer(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Portal client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPortal(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaPortalClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaPortal(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Portal client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPortal(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaPortalClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaPortal(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void BindConfiguration(IConfigurationSection section, HonuaGeoServicesClientOptions options)
    {
        var auth = HonuaOptionsRegistration.BindBaseOptions(section, options);
        if (auth.ApiKey is not null) { options.ApiKey = auth.ApiKey; }
        if (auth.BearerToken is not null) { options.BearerToken = auth.BearerToken; }
        if (auth.AuthenticationAudience is not null) { options.AuthenticationAudience = auth.AuthenticationAudience; }
        if (auth.AuthenticationScopes is not null) { options.AuthenticationScopes = auth.AuthenticationScopes; }
    }

    private static void BindConfiguration(IConfigurationSection section, HonuaPortalClientOptions options)
    {
        var auth = HonuaOptionsRegistration.BindBaseOptions(section, options);
        if (auth.ApiKey is not null) { options.ApiKey = auth.ApiKey; }
        if (auth.BearerToken is not null) { options.BearerToken = auth.BearerToken; }
        if (auth.AuthenticationAudience is not null) { options.AuthenticationAudience = auth.AuthenticationAudience; }
        if (auth.AuthenticationScopes is not null) { options.AuthenticationScopes = auth.AuthenticationScopes; }
        var token = section[nameof(HonuaPortalClientOptions.Token)];
        if (!string.IsNullOrWhiteSpace(token)) { options.Token = token; }
    }
}
