// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Dependency injection registration extensions for Honua offline sync services.</summary>
public static class HonuaOfflineServiceCollectionExtensions
{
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
            sp.GetRequiredService<IHonuaFeatureQueryClient>(),
            sp.GetRequiredService<IHonuaFeatureEditClient>(),
            sp.GetRequiredService<OfflineSyncStores>()));
        services.TryAddTransient<IOfflineSyncRunner>(sp => sp.GetRequiredService<OfflineSyncEngine>());

        return services;
    }
}
