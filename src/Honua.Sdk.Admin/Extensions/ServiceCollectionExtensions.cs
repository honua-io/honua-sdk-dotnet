// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Admin.Extensions;

/// <summary>
/// Extension methods for registering the Honua Admin client with dependency injection.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Honua Admin client and related services with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; primary HTTP handler and resilience pipeline configuration are derived from
    /// that snapshot.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaAdmin(
        this IServiceCollection services,
        Action<HonuaAdminClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddAdminOptions(services, snapshot);
        var httpBuilder = services.AddHttpClient<IHonuaAdminClient, HonuaAdminClient>(client =>
        {
            ConfigureClientFromSnapshot(client, snapshot);
        })
        .AddHttpMessageHandler(_ => new HonuaAdminAuthHandler(Options.Create(snapshot)));
        httpBuilder.AddTypedClient<IHonuaCatalogClient>(httpClient => new HonuaCatalogClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminApiKeysClient>(httpClient => new HonuaAdminClient(httpClient));

        // Register each role-segregated sub-interface as a forwarding alias to
        // IHonuaAdminClient so consumers can inject the narrowest contract they
        // need (Services, Connections, Deploy, etc.) without taking a dependency
        // on the full aggregate surface.
        RegisterAdminFacetAliases(services);

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot);
        return services;
    }

    private static void RegisterAdminFacetAliases(IServiceCollection services)
    {
        services.AddTransient<IHonuaAdminFoldersClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminServicesClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminMetadataClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminCompatibilityClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminManifestClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminConnectionsClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminLayersClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminStylesClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminConfigClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminIdentityClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminRolesClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminUsersClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminLicenseClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminObservabilityClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminOpsClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminAlertsClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminFeatureEventsClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminStreamingOperationsClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminDeployClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
        services.AddTransient<IHonuaAdminRasterImportClient>(sp => sp.GetRequiredService<IHonuaAdminClient>());
    }

    /// <summary>
    /// Registers the Honua catalog discovery client with the DI container.
    /// Uses the same <see cref="HonuaAdminClientOptions"/> and <see cref="HonuaAdminAuthHandler"/>
    /// as the Admin client for authentication and base address configuration.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaCatalog(
        this IServiceCollection services,
        Action<HonuaAdminClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddAdminOptions(services, snapshot);
        var httpBuilder = services.AddHttpClient<IHonuaCatalogClient, HonuaCatalogClient>(client =>
        {
            ConfigureClientFromSnapshot(client, snapshot);
        })
        .AddHttpMessageHandler(_ => new HonuaAdminAuthHandler(Options.Create(snapshot)));

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot);
        return services;
    }

    /// <summary>
    /// Registers the Honua Geocoding client and related services with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; HTTP client settings, authentication, primary handler, and resilience pipeline
    /// configuration are derived consistently from that snapshot.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaGeocoding(
        this IServiceCollection services,
        Action<HonuaAdminClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddAdminOptions(services, snapshot);
        var httpBuilder = services.AddHttpClient(nameof(HonuaGeocodingClient), client =>
        {
            ConfigureClientFromSnapshot(client, snapshot);
        })
        .AddHttpMessageHandler(_ => new HonuaAdminAuthHandler(Options.Create(snapshot)));
        httpBuilder.AddTypedClient<IHonuaGeocodingClient>(httpClient => new HonuaGeocodingClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaBatchGeocodingClient>(httpClient => new HonuaGeocodingClient(httpClient));

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot);
        return services;
    }

    private static void TryAddAdminOptions(IServiceCollection services, HonuaAdminClientOptions snapshot)
    {
        // Keep a first-registration IOptions<T> fallback for consumers that resolve
        // options directly; typed Admin/Catalog/Geocoding clients close over their own snapshot.
        services.TryAddSingleton<IOptions<HonuaAdminClientOptions>>(Options.Create(snapshot));
        services.TryAddTransient<HonuaAdminAuthHandler>();
    }

    private static void ConfigureClientFromSnapshot(HttpClient client, HonuaAdminClientOptions snapshot)
    {
        client.BaseAddress = snapshot.BaseAddress;
        client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(
            snapshot.Timeout,
            snapshot.EnableRetry);
    }

    private static HonuaAdminClientOptions CaptureSnapshot(Action<HonuaAdminClientOptions> configure)
    {
        var snapshot = new HonuaAdminClientOptions();
        configure(snapshot);
        HonuaAdminClientOptions.ValidateBaseAddress(snapshot.BaseAddress);
        HonuaAdminClientOptions.ValidateTimeout(snapshot.Timeout);
        return snapshot;
    }
}
