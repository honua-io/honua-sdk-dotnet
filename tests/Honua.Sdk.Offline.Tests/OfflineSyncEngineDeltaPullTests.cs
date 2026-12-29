// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed class OfflineSyncEngineDeltaPullTests
{
    [Fact]
    public async Task PullAsync_WithReplicaCheckpoint_AppliesOnlyDeltaChangesAcrossWindows()
    {
        var manifest = CreateManifest();
        var queryClient = new CountingQueryClient();
        var replicaClient = new ScriptedReplicaClient(
            new ExtractChangesResult
            {
                ServerGen = 12,
                ExceededTransferLimit = true,
                LayerChanges =
                [
                    new LayerChangeSet
                    {
                        LayerId = 0,
                        AddFeaturesJson = ["""{"attributes":{"OBJECTID":101,"name":"Added"}}"""],
                    },
                ],
            },
            new ExtractChangesResult
            {
                ServerGen = 15,
                ExceededTransferLimit = false,
                LayerChanges =
                [
                    new LayerChangeSet
                    {
                        LayerId = 0,
                        UpdateFeaturesJson = ["""{"attributes":{"OBJECTID":102,"name":"Updated"}}"""],
                        DeleteIds = [103],
                    },
                ],
            });
        var featureStore = new RecordingFeatureStore();
        var journal = new EmptyJournal();
        var checkpoints = new InMemoryCheckpointStore(new OfflineSyncCheckpoint
        {
            PackageId = manifest.PackageId,
            SourceId = "parcels",
            ReplicaId = "rep-1",
            ServerGen = 10,
        });
        var engine = new OfflineSyncEngine(
            [queryClient],
            [],
            new OfflineSyncStores(featureStore, journal, checkpoints) { ReplicaClient = replicaClient });

        var result = await engine.PullAsync(manifest);

        Assert.Empty(result.Failures);
        Assert.Equal(0, queryClient.QueryCalls);
        Assert.Equal(["10", "12"], replicaClient.RequestedGens);
        Assert.Equal(["101", "102"], featureStore.SavedIds);
        Assert.Equal([103L], featureStore.DeletedObjectIds);
        Assert.Equal(15L, (await checkpoints.GetCheckpointAsync(manifest.PackageId, "parcels"))!.ServerGen);
    }

    [Fact]
    public async Task PullAsync_WhenReplicaExpires_FallsBackToFullRefreshAndKeepsQueuedEdits()
    {
        var manifest = CreateManifest();
        var queryClient = new CountingQueryClient(new FeatureRecord { Id = "200", Attributes = Attrs(200) });
        var replicaClient = new FailingReplicaClient(new ReplicaSyncException("Replica expired.") { ServerErrorCode = 1003 });
        var featureStore = new RecordingFeatureStore();
        var journal = new EmptyJournal(new OfflineChangeJournalEntry
        {
            OperationId = "op-1",
            PackageId = manifest.PackageId,
            SourceId = "parcels",
            Source = manifest.Sources[0].Source.ToFeatureSource(),
            OperationKind = OfflineEditOperationKind.Update,
            Feature = new FeatureEditFeature { Id = "200", Attributes = Attrs(200) },
        });
        var checkpoints = new InMemoryCheckpointStore(new OfflineSyncCheckpoint
        {
            PackageId = manifest.PackageId,
            SourceId = "parcels",
            ReplicaId = "expired",
            ServerGen = 10,
        });
        var engine = new OfflineSyncEngine(
            [queryClient],
            [],
            new OfflineSyncStores(featureStore, journal, checkpoints) { ReplicaClient = replicaClient });

        var result = await engine.PullAsync(manifest);

        Assert.Empty(result.Failures);
        Assert.Equal(1, queryClient.QueryCalls);
        Assert.Empty(featureStore.SavedIds);
        Assert.Single(await journal.GetUnsentAsync(manifest.PackageId));
    }

    [Fact]
    public async Task PullAsync_DeltaPullProtectsQueuedLocalDeleteAndUpdate()
    {
        var manifest = CreateManifest();
        var replicaClient = new ScriptedReplicaClient(new ExtractChangesResult
        {
            ServerGen = 11,
            LayerChanges =
            [
                new LayerChangeSet
                {
                    LayerId = 0,
                    UpdateFeaturesJson = ["""{"attributes":{"OBJECTID":5,"name":"Server"}}"""],
                    DeleteIds = [5, 6],
                },
            ],
        });
        var featureStore = new RecordingFeatureStore();
        var journal = new EmptyJournal(new OfflineChangeJournalEntry
        {
            OperationId = "op-edit",
            PackageId = manifest.PackageId,
            SourceId = "parcels",
            Source = manifest.Sources[0].Source.ToFeatureSource(),
            OperationKind = OfflineEditOperationKind.Update,
            Feature = new FeatureEditFeature { Id = "5", Attributes = Attrs(5) },
        });
        var checkpoints = new InMemoryCheckpointStore(new OfflineSyncCheckpoint
        {
            PackageId = manifest.PackageId,
            SourceId = "parcels",
            ReplicaId = "rep-1",
            ServerGen = 10,
        });
        var engine = new OfflineSyncEngine(
            [new CountingQueryClient()],
            [],
            new OfflineSyncStores(featureStore, journal, checkpoints) { ReplicaClient = replicaClient });

        var result = await engine.PullAsync(manifest);

        Assert.Empty(result.Failures);
        Assert.Empty(featureStore.SavedIds);
        Assert.Equal([6L], featureStore.DeletedObjectIds);
    }

    private static OfflinePackageManifest CreateManifest() => new()
    {
        PackageId = "pkg-delta",
        Sources =
        [
            new OfflineSourceDescriptor
            {
                SourceId = "parcels",
                Source = new SourceDescriptor
                {
                    Id = "parcels",
                    Protocol = FeatureProtocolIds.GeoServicesFeatureService,
                    Locator = new SourceLocator { ServiceId = "Parcels", LayerId = 0 },
                },
            },
        ],
    };

    private static Dictionary<string, JsonElement> Attrs(int id)
        => new() { ["OBJECTID"] = JsonSerializer.SerializeToElement(id) };

    private sealed class CountingQueryClient(params FeatureRecord[] features) : IHonuaFeatureQueryClient
    {
        public string ProviderName => FeatureProtocolIds.GeoServicesFeatureService;
        public int QueryCalls { get; private set; }
        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
        {
            QueryCalls++;
            return Task.FromResult(new FeatureQueryResult
            {
                ProviderName = ProviderName,
                Features = features,
                NumberReturned = features.Length,
                NumberMatched = features.Length,
                ObjectIdFieldName = "OBJECTID",
            });
        }

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            yield return await QueryAsync(request, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class ScriptedReplicaClient(params ExtractChangesResult[] pages) : IReplicaSyncClient
    {
        private int _index;
        public List<string?> RequestedGens { get; } = [];
        public Task<CreateReplicaResult> CreateReplicaAsync(string serviceId, string replicaName, IReadOnlyList<int>? layerIds = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<ExtractChangesResult> ExtractChangesAsync(string serviceId, string replicaId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<ExtractChangesResult> ExtractChangesAsync(string serviceId, string replicaId, string? sinceServerGen, CancellationToken cancellationToken = default)
        {
            RequestedGens.Add(sinceServerGen);
            return Task.FromResult(pages[_index++]);
        }
        public Task<SynchronizeResult> SynchronizeReplicaAsync(string serviceId, string replicaId, string syncDirection = "download", CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task UnRegisterReplicaAsync(string serviceId, string replicaId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FailingReplicaClient(Exception error) : IReplicaSyncClient
    {
        public Task<CreateReplicaResult> CreateReplicaAsync(string serviceId, string replicaName, IReadOnlyList<int>? layerIds = null, CancellationToken cancellationToken = default)
            => throw error;
        public Task<ExtractChangesResult> ExtractChangesAsync(string serviceId, string replicaId, CancellationToken cancellationToken = default)
            => throw error;
        public Task<ExtractChangesResult> ExtractChangesAsync(string serviceId, string replicaId, string? sinceServerGen, CancellationToken cancellationToken = default)
            => throw error;
        public Task<SynchronizeResult> SynchronizeReplicaAsync(string serviceId, string replicaId, string syncDirection = "download", CancellationToken cancellationToken = default)
            => throw error;
        public Task UnRegisterReplicaAsync(string serviceId, string replicaId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class RecordingFeatureStore : IOfflineFeatureStore
    {
        public List<string> SavedIds { get; } = [];
        public List<long> DeletedObjectIds { get; } = [];
        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
        {
            SavedIds.AddRange(page.Result.Features.Select(f => f.Id!));
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>([]);
        public Task DeleteFeaturesAsync(string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds, CancellationToken cancellationToken = default)
        {
            DeletedObjectIds.AddRange(objectIds);
            return Task.CompletedTask;
        }
    }

    private sealed class EmptyJournal(params OfflineChangeJournalEntry[] unsent) : IOfflineChangeJournal
    {
        public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(string packageId, int maxCount, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(unsent);
        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(unsent);
        public Task MarkSucceededAsync(string operationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MarkPendingAsync(string operationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StoreDeliveryAsync(string operationId, OfflineEditDelivery delivery, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MarkRetryAsync(OfflineRetryCheckpoint checkpoint, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MarkFailedAsync(string operationId, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<OfflineFailedEdit>> GetFailedAsync(string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFailedEdit>>([]);
        public Task RetryFailedAsync(string operationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DiscardAsync(string operationId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MarkConflictAsync(OfflineConflictEnvelope conflict, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class InMemoryCheckpointStore(OfflineSyncCheckpoint? initial) : IOfflineSyncCheckpointStore
    {
        private OfflineSyncCheckpoint? _checkpoint = initial;
        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(string packageId, string sourceId, CancellationToken cancellationToken = default)
            => Task.FromResult(_checkpoint);
        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
        {
            _checkpoint = checkpoint;
            return Task.CompletedTask;
        }
    }
}
