// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Dependency injection registration extensions for Honua offline sync services.</summary>
public static class HonuaOfflineServiceCollectionExtensions
{
    private const string ReplicaSyncHttpClientName = "Honua.Sdk.Offline.ReplicaSync";

    /// <summary>Registers <see cref="OfflineSyncEngine"/> and <see cref="IOfflineSyncRunner"/> using DI-registered offline stores and feature clients.</summary>
    public static IServiceCollection AddHonuaOffline(
        this IServiceCollection services,
        OfflineSyncEngineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var effective = options ?? new OfflineSyncEngineOptions();
        effective.Validate();

        services.AddSingleton(effective);
        services.TryAddTransient(sp => new OfflineSyncStores(
            sp.GetRequiredService<IOfflineFeatureStore>(),
            sp.GetRequiredService<IOfflineChangeJournal>(),
            sp.GetRequiredService<IOfflineSyncCheckpointStore>())
        {
            StateStore = sp.GetService<IOfflineSyncStateStore>(),
            ConflictStore = sp.GetService<IOfflineConflictStore>(),
            Options = sp.GetRequiredService<OfflineSyncEngineOptions>(),
            Logger = sp.GetService<ILogger<OfflineSyncEngine>>(),
        });
        services.TryAddTransient<OfflineSyncEngine>(sp => new OfflineSyncEngine(
            GetClients<IHonuaFeatureQueryClient>(sp),
            GetClients<IHonuaFeatureEditClient>(sp),
            sp.GetRequiredService<OfflineSyncStores>()));
        services.TryAddTransient<IOfflineSyncRunner>(sp => sp.GetRequiredService<OfflineSyncEngine>());

        return services;
    }

    private static IEnumerable<TClient> GetClients<TClient>(IServiceProvider services)
        where TClient : class
        => services.GetServices<TClient>().Concat(services.GetKeyedServices<TClient>(KeyedService.AnyKey));

    /// <summary>Registers <see cref="ReplicaSyncClient"/>, <see cref="IReplicaSyncClient"/>, and <see cref="IReplicaUpdateClient"/> with Honua auth, telemetry, and resilience handlers.</summary>
    public static IServiceCollection AddHonuaReplicaSync(
        this IServiceCollection services,
        Action<HonuaReplicaSyncClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(
            services,
            configure,
            HonuaReplicaSyncClientOptions.Validate);
        HonuaOptionsRegistration.RegisterOrigin<HonuaReplicaSyncClientOptions>(
            services,
            nameof(IReplicaSyncClient));

        var httpBuilder = services.AddHttpClient(ReplicaSyncHttpClientName, (sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaReplicaSyncClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaReplicaSyncClientOptions>(
            sp.GetRequiredService<IOptions<HonuaReplicaSyncClientOptions>>().Value,
            "replica-sync",
            HonuaReplicaSyncClientOptions.ValidateBaseAddress));

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaReplicaSyncClientOptions>(snapshot);

        services.AddTransient(sp =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaReplicaSyncClientOptions>>().Value;
            var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient(ReplicaSyncHttpClientName);
            return new ReplicaSyncClient(httpClient, options.MaxResponseBytes);
        });
        services.AddTransient<IReplicaSyncClient>(sp => sp.GetRequiredService<ReplicaSyncClient>());
        services.AddTransient<IReplicaUpdateClient>(sp => sp.GetRequiredService<ReplicaSyncClient>());

        return services;
    }

    /// <summary>Registers <see cref="IReplicaSyncClient"/> targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaReplicaSync(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaReplicaSyncClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaReplicaSync(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers <see cref="IReplicaSyncClient"/> configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaReplicaSync(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaReplicaSyncClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaReplicaSync(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaReplicaSyncClientOptions.MaxResponseBytes), value => options.MaxResponseBytes = value);
            configure?.Invoke(options);
        });
    }
}
