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
using OfflineConflictConsole;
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
            [CreateClient(protocol, http, channel)], [], new OfflineSyncStores(store, new InMemoryChangeJournal(), store));

        var result = await engine.PullAsync(CreateManifest(protocol));

        Assert.Empty(result.Failures);
        Assert.Equal(FeatureCount, result.StoredFeatureCount);
        Assert.Equal(FeatureCount, store.Ids.Count);
        Assert.Equal(ExpectedRequests(protocol), handler.RequestCount);
    }

    private static int ExpectedRequests(string protocol) => protocol switch
    {
        FeatureProtocolIds.Grpc => 1,
        // Only an empty page proves the end of a GeoServices REST read.
        FeatureProtocolIds.GeoServicesFeatureService => (FeatureCount / PageSize) + 1,
        _ => FeatureCount / PageSize,
    };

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
}
