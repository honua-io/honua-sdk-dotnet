// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Offline.Tests;

public sealed class OfflineSyncDiTests
{
    [Fact]
    public void OfflineSyncEngine_StoresConstructor_ValidatesAndConstructs()
    {
        var store = new StubStore();
        var stores = new OfflineSyncStores(store, store, store)
        {
            Options = new OfflineSyncEngineOptions { PullPageSize = 50 },
        };

        var engine = new OfflineSyncEngine(new StubFeatureClient(), new StubFeatureClient(), stores);
        Assert.NotNull(engine);
    }

    [Fact]
    public void AddHonuaOffline_ResolvesRunnerWithScopedStoresUnderValidateScopes()
    {
        var services = new ServiceCollection();
        services.AddScoped<IOfflineFeatureStore, StubStore>();
        services.AddScoped<IOfflineChangeJournal, StubStore>();
        services.AddScoped<IOfflineSyncCheckpointStore, StubStore>();
        services.AddSingleton<IHonuaFeatureQueryClient, StubFeatureClient>();
        services.AddSingleton<IHonuaFeatureEditClient, StubFeatureClient>();
        services.AddHonuaOffline(o => o.PullPageSize = 25);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var runner = scope.ServiceProvider.GetRequiredService<IOfflineSyncRunner>();
        Assert.IsType<OfflineSyncEngine>(runner);
    }

    private sealed class StubFeatureClient : IHonuaFeatureQueryClient, IHonuaFeatureEditClient
    {
        public string ProviderName => "stub";

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new FeatureQueryResult());

        public async IAsyncEnumerable<FeatureRecord> StreamAsync(
            FeatureQueryRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield break;
        }

        public Task<FeatureEditResult> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new FeatureEditResult());
    }

    private sealed class StubStore : IOfflineFeatureStore, IOfflineChangeJournal, IOfflineSyncCheckpointStore
    {
        public Task UpsertFeaturesAsync(string layerKey, IReadOnlyList<OfflineFeatureRecord> features, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DeleteFeaturesAsync(string layerKey, IReadOnlyList<string> featureIds, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineFeatureRecord>> GetFeaturesAsync(string layerKey, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OfflineFeatureRecord>>([]);

        public Task EnqueueAsync(OfflinePendingChange change, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<OfflinePendingChange>> GetPendingChangesAsync(string layerKey, int maxCount, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OfflinePendingChange>>([]);

        public Task MarkCompletedAsync(IReadOnlyList<string> changeIds, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkFailedAsync(string changeId, string errorMessage, bool isConflict = false, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(string layerKey, CancellationToken cancellationToken = default) => Task.FromResult<OfflineSyncCheckpoint?>(null);

        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
