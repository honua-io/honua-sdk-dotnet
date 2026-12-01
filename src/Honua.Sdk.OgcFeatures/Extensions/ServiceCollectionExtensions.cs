// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.OgcFeatures.Styles;
using Honua.Sdk.OgcFeatures.Tiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Extensions;

/// <summary>
/// Extension methods for registering Honua OGC API Features clients with dependency injection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Honua OGC API Features client and related services with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; primary HTTP handler and resilience pipeline configuration are derived from
    /// that snapshot, so side-effecting <paramref name="configure"/> delegates are safe.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaOgcFeatures(
        this IServiceCollection services,
        Action<HonuaOgcFeaturesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, ValidateOptions);
        HonuaOptionsRegistration.RegisterOrigin<HonuaOgcFeaturesClientOptions>(services, nameof(IHonuaOgcFeaturesClient));
        var httpBuilder = services.AddHttpClient<HonuaOgcFeaturesClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaOgcFeaturesClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaOgcFeaturesClientOptions>(sp.GetRequiredService<IOptions<HonuaOgcFeaturesClientOptions>>().Value, "ogc-features", HonuaOgcFeaturesClientOptions.ValidateBaseAddress));
        services.AddTransient<IHonuaOgcFeaturesClient>(sp => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddTransient<IHonuaOgcFeaturesEditClient>(sp => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddTransient<IHonuaOgcFeaturesPatchClient>(sp => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddTransient<IHonuaFeatureQueryClient>(sp => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddKeyedTransient<IHonuaFeatureQueryClient>(
            FeatureProtocolIds.OgcFeatures,
            (sp, _) => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddTransient<IHonuaFeatureEditClient>(sp => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddKeyedTransient<IHonuaFeatureEditClient>(
            FeatureProtocolIds.OgcFeatures,
            (sp, _) => sp.GetRequiredService<HonuaOgcFeaturesClient>());
        services.AddTransient<IHonuaFeatureAttachmentClient>(sp => sp.GetRequiredService<HonuaOgcFeaturesClient>());

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaOgcFeaturesClientOptions>(snapshot);

        var stylesBuilder = services.AddHttpClient<HonuaOgcStylesClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaOgcFeaturesClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaOgcFeaturesClientOptions>(sp.GetRequiredService<IOptions<HonuaOgcFeaturesClientOptions>>().Value, "ogc-features", HonuaOgcFeaturesClientOptions.ValidateBaseAddress));
        services.AddTransient<IHonuaOgcStylesClient>(sp => sp.GetRequiredService<HonuaOgcStylesClient>());

        stylesBuilder.ConfigureHonuaRestHttpClient<HonuaOgcFeaturesClientOptions>(snapshot);

        return services;
    }

    /// <summary>Registers the Honua OGC API Tiles client using the supplied <paramref name="configure"/> delegate.</summary>
    public static IServiceCollection AddHonuaOgcTiles(
        this IServiceCollection services,
        Action<HonuaOgcFeaturesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegisterNamed(
            services,
            nameof(HonuaOgcTilesClient),
            new HonuaNamedOptionsRegistration<HonuaOgcFeaturesClientOptions>(configure, ValidateOptions));

        var httpBuilder = services.AddHttpClient<HonuaOgcTilesClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptionsMonitor<HonuaOgcFeaturesClientOptions>>().Get(nameof(HonuaOgcTilesClient));
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaOgcFeaturesClientOptions>(
            sp.GetRequiredService<IOptionsMonitor<HonuaOgcFeaturesClientOptions>>().Get(nameof(HonuaOgcTilesClient)),
            "ogc-features",
            HonuaOgcFeaturesClientOptions.ValidateBaseAddress));
        services.AddTransient<IHonuaOgcTilesClient>(sp => sp.GetRequiredService<HonuaOgcTilesClient>());

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            nameof(HonuaOgcTilesClient),
            new HonuaNamedHttpOptions<HonuaOgcFeaturesClientOptions>(snapshot));

        return services;
    }

    private static void ValidateOptions(HonuaOgcFeaturesClientOptions options)
    {
        HonuaOgcFeaturesClientOptions.ValidateBaseAddress(options.BaseAddress);
        HonuaOgcFeaturesClientOptions.ValidateTimeout(options.Timeout);
    }
}
