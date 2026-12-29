// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.MapServer;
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaGeoServicesClientOptions.FeatureServerMaxResponseBytes), value => options.FeatureServerMaxResponseBytes = value);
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua MapServer client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaMapServer(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaMapServerClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaMapServer(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua MapServer client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaMapServer(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaMapServerClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaMapServer(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaMapServerClientOptions.MaxImageBytes), value => options.MaxImageBytes = value);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua VectorTileServer client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaVectorTileServer(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaVectorTileServer(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua VectorTileServer client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaVectorTileServer(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaVectorTileServer(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua VersionManagementServer client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaVersionManagement(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaVersionManagement(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua VersionManagementServer client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaVersionManagement(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaGeoServicesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaVersionManagement(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua StaticMap client targeting <paramref name="baseAddress"/>.</summary>
    public static IServiceCollection AddHonuaStaticMap(
        this IServiceCollection services,
        Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaStaticMap(options => options.BaseAddress = baseAddress);
    }

    /// <summary>Registers the Honua StaticMap client configured from an <see cref="IConfigurationSection"/>.</summary>
    public static IServiceCollection AddHonuaStaticMap(
        this IServiceCollection services,
        IConfigurationSection configurationSection)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaStaticMap(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaGeoServicesClientOptions.StaticMapMaxResponseBytes), value => options.StaticMapMaxResponseBytes = value);
        });
    }

    /// <summary>Registers the Honua PrintingTools client targeting <paramref name="baseAddress"/>.</summary>
    public static IServiceCollection AddHonuaPrinting(
        this IServiceCollection services,
        Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaPrinting(options => options.BaseAddress = baseAddress);
    }

    /// <summary>Registers the Honua PrintingTools client configured from an <see cref="IConfigurationSection"/>.</summary>
    public static IServiceCollection AddHonuaPrinting(
        this IServiceCollection services,
        IConfigurationSection configurationSection)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaPrinting(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaGeoServicesClientOptions.PrintingServiceId), value => options.PrintingServiceId = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaGeoServicesClientOptions.PrintingMaxResponseBytes), value => options.PrintingMaxResponseBytes = value);
        });
    }
}
