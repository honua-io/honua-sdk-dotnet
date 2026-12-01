// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Admin.Extensions;

/// <summary>Extension methods for registering Honua Admin, Catalog, and Geocoding clients with dependency injection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the Honua Admin client, its role-segregated facet interfaces, and the catalog client.</summary>
    public static IServiceCollection AddHonuaAdmin(
        this IServiceCollection services,
        Action<HonuaAdminClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterAdminNamedOptions(services, nameof(IHonuaAdminClient), configure);
        HonuaOptionsRegistration.RegisterNamedOrigin<HonuaAdminClientOptions>(
            services, nameof(IHonuaAdminClient), nameof(IHonuaAdminClient));
        HonuaOptionsRegistration.RegisterNamedOrigin<HonuaAdminClientOptions>(
            services, nameof(IHonuaCatalogClient), nameof(IHonuaAdminClient));

        var httpBuilder = services.AddHttpClient<IHonuaAdminClient, HonuaAdminClient>((sp, client) =>
            ConfigureClientFromOptions(client, GetNamedOptions(sp, nameof(IHonuaAdminClient))))
            .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaAdminClientOptions>(
                GetNamedOptions(sp, nameof(IHonuaAdminClient)), "admin", HonuaAdminClientOptions.ValidateBaseAddress));
        httpBuilder.AddTypedClient<IHonuaCatalogClient>(httpClient => new HonuaCatalogClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminApiKeysClient>(httpClient => new HonuaAdminClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminImportClient>(httpClient => new HonuaAdminClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminExportClient>(httpClient => new HonuaAdminClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminMigrationClient>(httpClient => new HonuaAdminClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminWebhookChannelsClient>(httpClient => new HonuaAdminClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaAdminSchedulesClient>(httpClient => new HonuaAdminClient(httpClient));

        RegisterAdminFacetAliases(services);

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            nameof(IHonuaAdminClient),
            new HonuaNamedHttpOptions<HonuaAdminClientOptions>(snapshot));
        return services;
    }

    /// <summary>Registers the Honua catalog discovery client with the DI container.</summary>
    public static IServiceCollection AddHonuaCatalog(
        this IServiceCollection services,
        Action<HonuaAdminClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterAdminNamedOptions(services, nameof(IHonuaCatalogClient), configure);
        HonuaOptionsRegistration.RegisterNamedOrigin<HonuaAdminClientOptions>(
            services, nameof(IHonuaCatalogClient), nameof(IHonuaCatalogClient));

        var httpBuilder = services.AddHttpClient<IHonuaCatalogClient, HonuaCatalogClient>((sp, client) =>
            ConfigureClientFromOptions(client, GetNamedOptions(sp, nameof(IHonuaCatalogClient))))
            .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaAdminClientOptions>(
                GetNamedOptions(sp, nameof(IHonuaCatalogClient)), "admin", HonuaAdminClientOptions.ValidateBaseAddress));

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            nameof(IHonuaCatalogClient),
            new HonuaNamedHttpOptions<HonuaAdminClientOptions>(snapshot));
        return services;
    }

    /// <summary>Registers the Honua Geocoding client and batch geocoding interface with the DI container.</summary>
    public static IServiceCollection AddHonuaGeocoding(
        this IServiceCollection services,
        Action<HonuaAdminClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterAdminNamedOptions(services, nameof(HonuaGeocodingClient), configure);
        var httpBuilder = services.AddHttpClient(nameof(HonuaGeocodingClient), (sp, client) =>
            ConfigureClientFromOptions(client, GetNamedOptions(sp, nameof(HonuaGeocodingClient))))
            .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaAdminClientOptions>(
                GetNamedOptions(sp, nameof(HonuaGeocodingClient)), "admin", HonuaAdminClientOptions.ValidateBaseAddress));
        httpBuilder.AddTypedClient<IHonuaGeocodingClient>(httpClient => new HonuaGeocodingClient(httpClient));
        httpBuilder.AddTypedClient<IHonuaBatchGeocodingClient>(httpClient => new HonuaGeocodingClient(httpClient));

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            nameof(HonuaGeocodingClient),
            new HonuaNamedHttpOptions<HonuaAdminClientOptions>(snapshot));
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

    private static HonuaAdminClientOptions RegisterAdminNamedOptions(
        IServiceCollection services,
        string name,
        Action<HonuaAdminClientOptions> configure)
    {
        var snapshot = HonuaOptionsRegistration.CaptureAndRegisterNamed(
            services,
            name,
            new HonuaNamedOptionsRegistration<HonuaAdminClientOptions>(configure, ValidateOptions));
        if (!services.Any(d => d.ServiceType == typeof(IConfigureOptions<HonuaAdminClientOptions>)
            && d.ImplementationInstance is ConfigureNamedOptions<HonuaAdminClientOptions> named
            && named.Name == Options.DefaultName))
        {
            services.AddOptions<HonuaAdminClientOptions>().Configure(configure);
        }

        return snapshot;
    }

    private static HonuaAdminClientOptions GetNamedOptions(IServiceProvider sp, string name)
        => sp.GetRequiredService<IOptionsMonitor<HonuaAdminClientOptions>>().Get(name);

    private static void ConfigureClientFromOptions(HttpClient client, HonuaAdminClientOptions options)
    {
        client.BaseAddress = options.BaseAddress;
        client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(
            options.Timeout,
            options.EnableRetry);
    }

    private static void ValidateOptions(HonuaAdminClientOptions options)
    {
        HonuaAdminClientOptions.ValidateBaseAddress(options.BaseAddress);
        HonuaAdminClientOptions.ValidateTimeout(options.Timeout);
    }
}
