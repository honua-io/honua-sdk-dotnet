// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.OgcFeatures.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class OfflineTransportPipelineTests
{
    [Fact]
    public async Task OfflineSyncEngine_WithDiRegisteredOgcClient_RecordsRetryableFailuresOnTransportErrors()
    {
        var services = new ServiceCollection();
        services.AddHonuaOgcFeatures(options =>
        {
            options.BaseAddress = new Uri("https://maps.example.test");
            options.EnableRetry = false;
            options.PrimaryHttpMessageHandlerFactory = () => new ThrowingTransportHandler();
        });

        using var provider = services.BuildServiceProvider();
        var store = new InMemoryOfflineStore();
        var journal = new InMemoryChangeJournal([CreatePendingAddOperation()]);
        var engine = new OfflineSyncEngine(
            provider.GetServices<IHonuaFeatureQueryClient>(),
            provider.GetServices<IHonuaFeatureEditClient>(),
            new OfflineSyncStores(store, journal, store) { StateStore = store });

        var result = await engine.SyncAsync(CreateManifest());

        Assert.False(result.Succeeded);
        Assert.Equal(1, result.Push.RetryableFailures);
        Assert.Equal(0, result.Push.FatalFailures);
        var pushFailure = Assert.Single(result.Push.Failures);
        Assert.True(pushFailure.Retryable);
        Assert.Contains("https://maps.example.test", pushFailure.Reason, StringComparison.Ordinal);
        Assert.Single(journal.RetryCheckpoints);

        var pullFailure = Assert.Single(result.Pull.Failures);
        Assert.Equal("parks", pullFailure.SourceId);
        Assert.True(pullFailure.Retryable);
        Assert.Contains("https://maps.example.test", pullFailure.Reason, StringComparison.Ordinal);
    }

    private static OfflinePackageManifest CreateManifest()
        => new()
        {
            PackageId = "pkg-di-1",
            DisplayName = "DI Pipeline Test",
            Sources =
            [
                new OfflineSourceDescriptor
                {
                    SourceId = "parks",
                    Source = new SourceDescriptor
                    {
                        Id = "parks",
                        Protocol = FeatureProtocolIds.OgcFeatures,
                        Locator = new SourceLocator { CollectionId = "parks" },
                    },
                    PageSize = 50,
                },
            ],
        };

    private static OfflineChangeJournalEntry CreatePendingAddOperation()
        => new()
        {
            OperationId = "op-di-1",
            PackageId = "pkg-di-1",
            SourceId = "parks",
            Source = new FeatureSource { CollectionId = "parks" },
            OperationKind = OfflineEditOperationKind.Add,
            Feature = new FeatureEditFeature
            {
                Attributes = new Dictionary<string, JsonElement>
                {
                    ["name"] = JsonSerializer.SerializeToElement("Kapiolani"),
                },
            },
        };

    private sealed class ThrowingTransportHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => throw new HttpRequestException(HttpRequestError.ConnectionError, "Simulated refused connection");
    }

    private sealed class InMemoryOfflineStore : IOfflineFeatureStore, IOfflineSyncCheckpointStore, IOfflineSyncStateStore
    {
        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
            string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>([]);

        public Task DeleteFeaturesAsync(
            string packageId,
            string sourceId,
            IReadOnlyList<string> featureIds,
            IReadOnlyList<long> objectIds,
            CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
            string packageId,
            string sourceId,
            CancellationToken cancellationToken = default)
            => Task.FromResult<OfflineSyncCheckpoint?>(null);

        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<OfflineSyncState?> GetStateAsync(
            string packageId,
            string? sourceId = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<OfflineSyncState?>(null);

        public Task SaveStateAsync(OfflineSyncState state, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class InMemoryChangeJournal(IReadOnlyList<OfflineChangeJournalEntry> pending) : IOfflineChangeJournal
    {
        public List<OfflineRetryCheckpoint> RetryCheckpoints { get; } = [];

        public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
            string packageId,
            int maxCount,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(
                pending.Where(entry => entry.PackageId == packageId).Take(maxCount).ToArray());

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
            string packageId,
            CancellationToken cancellationToken = default)
            => GetPendingAsync(packageId, int.MaxValue, cancellationToken);

        public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
        {
            RetryCheckpoints.Add(checkpoint);
            return Task.CompletedTask;
        }

        public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(
            string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFailedEdit>>([]);

        public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
