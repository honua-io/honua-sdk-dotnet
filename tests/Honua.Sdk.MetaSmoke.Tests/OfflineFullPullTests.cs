// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Net.Client;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.Grpc;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Wfs;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class OfflineFullPullTests
{
    private const int FeatureCount = 60_000;
    private const int PageSize = 500;

    [Theory]
    [InlineData(FeatureProtocolIds.Grpc)]
    [InlineData(FeatureProtocolIds.GeoServicesFeatureService)]
    [InlineData(FeatureProtocolIds.OgcFeatures)]
    [InlineData(FeatureProtocolIds.Wfs)]
    public async Task PullAsync_StoresEveryFeatureOfALargeLayer(string protocol)
    {
        using var handler = new PagedFeatureHandler(FeatureCount);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://features.example.test/") };
        using var channel = GrpcChannel.ForAddress(http.BaseAddress, new GrpcChannelOptions { HttpHandler = handler });
        var store = new CountingFeatureStore();
        var engine = new OfflineSyncEngine(
            [CreateClient(protocol, http, channel)], [], new OfflineSyncStores(store, new EmptyJournal(), store));

        var result = await engine.PullAsync(CreateManifest(protocol));

        Assert.Empty(result.Failures);
        Assert.Equal(FeatureCount, result.StoredFeatureCount);
        Assert.Equal(FeatureCount, store.Ids.Count);
        Assert.Equal(protocol == FeatureProtocolIds.Grpc ? 1 : FeatureCount / PageSize, handler.RequestCount);
    }

    private static IHonuaFeatureQueryClient CreateClient(string protocol, HttpClient http, GrpcChannel channel) => protocol switch
    {
        FeatureProtocolIds.Grpc => new HonuaGrpcClient(channel),
        FeatureProtocolIds.GeoServicesFeatureService => new HonuaFeatureServerClient(http),
        FeatureProtocolIds.OgcFeatures => new HonuaOgcFeaturesClient(http),
        _ => new HonuaWfsClient(http),
    };

    private static OfflinePackageManifest CreateManifest(string protocol) => new()
    {
        PackageId = "large-layer",
        Sources =
        [
            new OfflineSourceDescriptor
            {
                SourceId = "parcels",
                PageSize = PageSize,
                Source = new SourceDescriptor
                {
                    Id = "parcels",
                    Protocol = protocol,
                    Locator = protocol switch
                    {
                        FeatureProtocolIds.OgcFeatures => new SourceLocator { CollectionId = "parcels" },
                        FeatureProtocolIds.Wfs => new SourceLocator { TypeName = "honua:parcels" },
                        _ => new SourceLocator { ServiceId = "parcels", LayerId = 0 },
                    },
                },
            },
        ],
    };

    private sealed class CountingFeatureStore : IOfflineFeatureStore, IOfflineSyncCheckpointStore
    {
        public HashSet<string> Ids { get; } = [];

        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
        {
            Ids.UnionWith(page.Result.Features.Select(feature => feature.Id!));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
            string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>([]);

        public Task DeleteFeaturesAsync(
            string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
            string packageId, string sourceId, CancellationToken cancellationToken = default)
            => Task.FromResult<OfflineSyncCheckpoint?>(null);

        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class EmptyJournal : IOfflineChangeJournal
    {
        public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
            string packageId, int maxCount, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>([]);

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
            string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>([]);

        public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(
            string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFailedEdit>>([]);

        public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
