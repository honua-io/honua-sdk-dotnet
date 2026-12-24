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
            Options = new OfflineSyncEngineOptions { BatchSize = 50 },
        };

        var engine = new OfflineSyncEngine([new StubFeatureClient()], [new StubFeatureClient()], stores);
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
        services.AddHonuaOffline(new OfflineSyncEngineOptions { BatchSize = 25 });

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var runner = scope.ServiceProvider.GetRequiredService<IOfflineSyncRunner>();
        Assert.IsType<OfflineSyncEngine>(runner);
    }

    private sealed class StubFeatureClient : IHonuaFeatureQueryClient, IHonuaFeatureEditClient
    {
        public string ProviderName => "stub";

        public FeatureEditCapabilities EditCapabilities { get; } = new();

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new FeatureQueryResult());

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask.ConfigureAwait(false);
            yield break;
        }

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new FeatureEditResponse());
    }

    private sealed class StubStore : IOfflineFeatureStore, IOfflineChangeJournal, IOfflineSyncCheckpointStore
    {
        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
            string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>([]);

        public Task DeleteFeaturesAsync(string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(string packageId, string sourceId, CancellationToken cancellationToken = default) => Task.FromResult<OfflineSyncCheckpoint?>(null);

        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(string packageId, int maxCount, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>([]);

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(string packageId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>([]);

        public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(
            string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFailedEdit>>([]);

        public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
