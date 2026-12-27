// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.Offline.Storage;

namespace Honua.Sdk.Offline.Tests;

public sealed class JsonFileOfflineSyncStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Join(Path.GetTempPath(), $"honua-offline-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task FeaturesCheckpointsAndState_SurviveStoreReload()
    {
        var path = Path.Join(_tempDir, "store.json");
        var source = new SourceDescriptor { Id = "parcels", Protocol = "geoservices" };
        using (var first = new JsonFileOfflineSyncStore(path))
        {
            await first.SaveFeaturesAsync(new OfflineFeaturePage
            {
                PackageId = "pkg-1",
                SourceId = "parcels",
                Source = source,
                RefreshId = "r1",
                Result = new FeatureQueryResult
                {
                    Features =
                    [
                        new FeatureRecord
                        {
                            Id = "10",
                            Attributes = new Dictionary<string, JsonElement>
                            {
                                ["OBJECTID"] = JsonElement.Parse("10"),
                            },
                        },
                    ],
                },
            });
            await first.SaveCheckpointAsync(new OfflineSyncCheckpoint
            {
                PackageId = "pkg-1",
                SourceId = "parcels",
                PulledFeatureCount = 1,
                ReplicaId = "rep-1",
                ServerGen = 42,
            });
            await first.SaveStateAsync(new OfflineSyncState
            {
                PackageId = "pkg-1",
                SourceId = "parcels",
                Phase = OfflineSyncPhase.Completed,
            });
        }

        using var reloaded = new JsonFileOfflineSyncStore(path);
        var outside = await reloaded.ListFeaturesOutsideRefreshAsync("pkg-1", "parcels", "r2");
        var checkpoint = await reloaded.GetCheckpointAsync("pkg-1", "parcels");
        var state = await reloaded.GetStateAsync("pkg-1", "parcels");

        Assert.Equal("10", Assert.Single(outside).Id);
        Assert.Equal("rep-1", checkpoint?.ReplicaId);
        Assert.Equal(42, checkpoint?.ServerGen);
        Assert.Equal(OfflineSyncPhase.Completed, state?.Phase);

        await reloaded.DeleteFeaturesAsync("pkg-1", "parcels", ["10"], []);
        Assert.Empty(await reloaded.ListFeaturesOutsideRefreshAsync("pkg-1", "parcels", "r2"));
    }

    [Fact]
    public async Task Journal_RewritesAssignedIdsAndPersistsRetryState()
    {
        var path = Path.Join(_tempDir, "journal.json");
        using (var first = new JsonFileOfflineSyncStore(path))
        {
            await first.EnqueueAsync(Edit("op-add", OfflineEditOperationKind.Add, -1));
            await first.EnqueueAsync(Edit("op-upd", OfflineEditOperationKind.Update, -1));
            await first.StoreDeliveryAsync("op-add", new OfflineEditDelivery
            {
                RefusalCount = 1,
                HasUnclearRefusal = true,
            });
            await first.MarkUploadedAsync("op-add", new FeatureEditResponse
            {
                AddResults =
                [
                    new FeatureEditResult
                    {
                        Succeeded = true,
                        ObjectId = 9001,
                    },
                ],
            });
            await first.MarkRetryAsync(new OfflineRetryCheckpoint
            {
                OperationId = "op-upd",
                PackageId = "pkg-1",
                SourceId = "parcels",
                AttemptCount = 2,
                RetryAfterUtc = DateTimeOffset.UtcNow.AddMinutes(-1),
                Reason = "transient",
            });
        }

        using var reloaded = new JsonFileOfflineSyncStore(path);
        var upd = Assert.Single(await reloaded.GetPendingAsync("pkg-1", 10));
        Assert.Equal("op-upd", upd.OperationId);
        Assert.Equal(9001, upd.Feature?.ObjectId);
        Assert.Equal(2, upd.AttemptCount);
    }

    [Fact]
    public async Task Journal_HandlesFailureRetryAndConflictResolution()
    {
        var path = Path.Join(_tempDir, "conflicts.json");
        using var store = new JsonFileOfflineSyncStore(path);
        await store.EnqueueAsync(Edit("op-upd", OfflineEditOperationKind.Update, 42));
        await store.MarkFailedAsync("op-upd", "permanent");
        Assert.Equal("permanent", Assert.Single(await store.GetFailedAsync("pkg-1")).Reason);

        await store.RetryFailedAsync("op-upd");
        Assert.Empty(await store.GetFailedAsync("pkg-1"));
        var retried = Assert.Single(await store.GetPendingAsync("pkg-1", 10));
        Assert.Equal(0, retried.AttemptCount);

        await store.MarkConflictAsync(new OfflineConflictEnvelope
        {
            OperationId = "op-upd",
            PackageId = "pkg-1",
            SourceId = "parcels",
            LocalOperation = retried,
            Reason = "version mismatch",
        });
        Assert.Single(await store.ListConflictsAsync("pkg-1"));
        await store.ResolveConflictAsync("op-upd");
        Assert.Empty(await store.ListConflictsAsync("pkg-1"));
    }

    [Fact]
    public async Task ClaimedEdit_IsRecoveredAsPendingAcrossReload_AndFailedPersistRollsBack()
    {
        var path = Path.Join(_tempDir, "crash.json");
        using (var first = new JsonFileOfflineSyncStore(path))
        {
            await first.EnqueueAsync(Edit("op-1", OfflineEditOperationKind.Update, 7));
            await first.StoreDeliveryAsync("op-1", new OfflineEditDelivery { RefusalCount = 2 });
            Assert.Single(await first.GetPendingAsync("pkg-1", 10));

            File.Delete(path);
            Directory.CreateDirectory(path);
            Directory.CreateDirectory(Path.Join(path, "blocker"));
            await Assert.ThrowsAnyAsync<Exception>(() => first.EnqueueAsync(new OfflineChangeJournalEntry
            {
                OperationId = "op-uncommitted",
                PackageId = "pkg-1",
                SourceId = "parcels",
                OperationKind = OfflineEditOperationKind.Delete,
                DeleteObjectIds = [99],
            }));
            Directory.Delete(path, recursive: true);
            await first.EnqueueAsync(Edit("op-ok", OfflineEditOperationKind.Update, 8));
        }

        using var reloaded = new JsonFileOfflineSyncStore(path);
        Assert.Equal("op-ok", Assert.Single(await reloaded.GetPendingAsync("pkg-1", 10)).OperationId);
    }

    [Fact]
    public async Task ClaimedEdit_IsRecoveredAsPendingAcrossReload()
    {
        var path = Path.Join(_tempDir, "claimed.json");
        using (var first = new JsonFileOfflineSyncStore(path))
        {
            await first.EnqueueAsync(Edit("op-1", OfflineEditOperationKind.Update, 7));
            await first.StoreDeliveryAsync("op-1", new OfflineEditDelivery { RefusalCount = 2 });
            Assert.Single(await first.GetPendingAsync("pkg-1", 10));
        }

        using var reloaded = new JsonFileOfflineSyncStore(path);
        var recovered = Assert.Single(await reloaded.GetPendingAsync("pkg-1", 10));
        Assert.Equal("op-1", recovered.OperationId);
        Assert.Equal(2, recovered.Delivery.RefusalCount);
    }

    [Fact]
    public async Task CorruptFile_ThrowsJsonException()
    {
        var path = Path.Join(_tempDir, "corrupt.json");
        Directory.CreateDirectory(_tempDir);
        await File.WriteAllTextAsync(path, "{not valid json");

        using var store = new JsonFileOfflineSyncStore(path);
        await Assert.ThrowsAsync<JsonException>(() => store.GetCheckpointAsync("pkg-1", "parcels"));
    }

    [Fact]
    public async Task MarkPendingAsync_DoesNotResurrectFailedOrClearRetryWindow()
    {
        var path = Path.Join(_tempDir, "mark-pending.json");
        using var store = new JsonFileOfflineSyncStore(path);
        await store.EnqueueAsync(Edit("op-failed", OfflineEditOperationKind.Update, 1));
        await store.MarkFailedAsync("op-failed", "permanent");
        await store.MarkPendingAsync("op-failed");
        Assert.Single(await store.GetFailedAsync("pkg-1"));
        Assert.Empty(await store.GetPendingAsync("pkg-1", 10));

        await store.EnqueueAsync(Edit("op-retry", OfflineEditOperationKind.Update, 2));
        await store.MarkRetryAsync(new OfflineRetryCheckpoint
        {
            OperationId = "op-retry",
            PackageId = "pkg-1",
            SourceId = "parcels",
            AttemptCount = 1,
            RetryAfterUtc = DateTimeOffset.UtcNow.AddHours(1),
            Reason = "transient",
        });
        await store.MarkPendingAsync("op-retry");
        Assert.Empty(await store.GetPendingAsync("pkg-1", 10));
    }

    [Fact]
    public async Task DeleteFeaturesAsync_MatchesStoredKeyWhenFeatureIdIsNull()
    {
        var path = Path.Join(_tempDir, "delete-by-key.json");
        var source = new SourceDescriptor { Id = "parcels", Protocol = "geoservices" };
        using var store = new JsonFileOfflineSyncStore(path);
        await store.SaveFeaturesAsync(new OfflineFeaturePage
        {
            PackageId = "pkg-1",
            SourceId = "parcels",
            Source = source,
            RefreshId = "r1",
            Result = new FeatureQueryResult
            {
                Features =
                [
                    new FeatureRecord
                    {
                        Id = null,
                        Attributes = new Dictionary<string, JsonElement>
                        {
                            ["OBJECTID"] = JsonElement.Parse("10"),
                        },
                    },
                ],
            },
        });

        await store.DeleteFeaturesAsync("pkg-1", "parcels", ["10"], []);
        Assert.Empty(await store.ListFeaturesOutsideRefreshAsync("pkg-1", "parcels", "r2"));
    }

    private static OfflineChangeJournalEntry Edit(string operationId, OfflineEditOperationKind kind, long objectId)
        => new()
        {
            OperationId = operationId,
            PackageId = "pkg-1",
            SourceId = "parcels",
            OperationKind = kind,
            Feature = new FeatureEditFeature { ObjectId = objectId },
        };
}
