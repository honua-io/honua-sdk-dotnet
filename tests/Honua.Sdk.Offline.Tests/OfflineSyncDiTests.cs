// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Honua.Sdk.Offline.Tests;

public sealed class OfflineSyncDiTests
{
    [Fact]
    public void OfflineSyncEngine_StoresConstructor_ValidatesAndConstructs()
    {
        var stores = new OfflineSyncStores(
            new Mock<IOfflineFeatureStore>().Object,
            new Mock<IOfflineChangeJournal>().Object,
            new Mock<IOfflineSyncCheckpointStore>().Object)
        {
            Options = new OfflineSyncEngineOptions { PullPageSize = 50 },
        };

        var engine = new OfflineSyncEngine(
            new Mock<IHonuaFeatureQueryClient>().Object,
            new Mock<IHonuaFeatureEditClient>().Object,
            stores);

        Assert.NotNull(engine);
    }

    [Fact]
    public void AddHonuaOffline_ResolvesRunnerWithScopedStoresUnderValidateScopes()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => new Mock<IOfflineFeatureStore>().Object);
        services.AddScoped(_ => new Mock<IOfflineChangeJournal>().Object);
        services.AddScoped(_ => new Mock<IOfflineSyncCheckpointStore>().Object);
        services.AddSingleton(new Mock<IHonuaFeatureQueryClient>().Object);
        services.AddSingleton(new Mock<IHonuaFeatureEditClient>().Object);
        services.AddHonuaOffline(o => o.PullPageSize = 25);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var runner = scope.ServiceProvider.GetRequiredService<IOfflineSyncRunner>();
        Assert.IsType<OfflineSyncEngine>(runner);
    }
}
