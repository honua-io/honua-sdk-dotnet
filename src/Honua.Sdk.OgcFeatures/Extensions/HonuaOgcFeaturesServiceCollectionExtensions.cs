// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Extensions;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Extensions;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wms.Extensions;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.OgcFeatures.Wmts.Extensions;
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaOgcFeaturesClientOptions.MaxResponseBytes), value => options.MaxResponseBytes = value);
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaOgcFeaturesClientOptions.MaxTileBytes), value => options.MaxTileBytes = value);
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
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaWfsClientOptions.MaxResponseBytes), value => options.MaxResponseBytes = value);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WebSocket feature stream client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaFeatureStream(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaFeatureStreamClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaFeatureStream(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WebSocket feature stream client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaFeatureStream(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaFeatureStreamClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaFeatureStream(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            BindStreamSettings(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua temporal history client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaTemporal(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaTemporalClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaTemporal(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua temporal history client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaTemporal(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaTemporalClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaTemporal(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WMS client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWms(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaWmsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaWms(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WMS client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWms(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaWmsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaWms(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaWmsClientOptions.DefaultVersion), value => options.DefaultVersion = value);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaWmsClientOptions.EndpointPathTemplate), value => options.EndpointPathTemplate = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaWmsClientOptions.MaxImageBytes), value => options.MaxImageBytes = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaWmsClientOptions.MaxMetadataBytes), value => options.MaxMetadataBytes = value);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WMTS client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWmts(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaWmtsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaWmts(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua WMTS client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWmts(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaWmtsClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaWmts(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadString(configurationSection, nameof(HonuaWmtsClientOptions.EndpointPathTemplate), value => options.EndpointPathTemplate = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaWmtsClientOptions.MaxTileBytes), value => options.MaxTileBytes = value);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaWmtsClientOptions.MaxCapabilitiesBytes), value => options.MaxCapabilitiesBytes = value);
            configure?.Invoke(options);
        });
    }

    private static void BindStreamSettings(IConfigurationSection section, HonuaFeatureStreamClientOptions options)
    {
        HonuaOptionsRegistration.TryReadInt(section, nameof(options.MaxMessageBytes), value => options.MaxMessageBytes = value);
        HonuaOptionsRegistration.TryReadInt(section, nameof(options.ReceiveBufferBytes), value => options.ReceiveBufferBytes = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(options.AutoReconnect), value => options.AutoReconnect = value);
        HonuaOptionsRegistration.TryReadInt(section, nameof(options.MaxReconnectAttempts), value => options.MaxReconnectAttempts = value);
        HonuaOptionsRegistration.TryReadTimeSpan(section, nameof(options.ReconnectBaseDelay), value => options.ReconnectBaseDelay = value);
        HonuaOptionsRegistration.TryReadTimeSpan(section, nameof(options.ReconnectMaxDelay), value => options.ReconnectMaxDelay = value);
        HonuaOptionsRegistration.TryReadTimeSpan(section, nameof(options.HeartbeatTimeout), value => options.HeartbeatTimeout = value);
    }
}
