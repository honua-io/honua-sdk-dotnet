// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// Kept under AheadOfPackage because the installed-package certification consumer compiles only
// top-level files in this project, and it does not reference the offline package.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
[Trait("Mutation", "Destructive")]
public sealed class OfflinePullProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    [ProtocolIntegrationFact(ProtocolIntegrationRequiredFixture.FeatureServerEditEntitlement)]
    public async Task PullAsync_FeatureDeletedOnTheServer_IsRemovedLocally()
    {
        using var timeout = fixture.CreateTimeoutScope(TimeSpan.FromSeconds(90));
        var store = new LocalCopy();
        var clients = fixture.Services.GetServices<IHonuaFeatureQueryClient>();
        var engine = new OfflineSyncEngine(clients, [], new OfflineSyncStores(store, store, store));
        var objectId = await AddFeatureAsync(timeout.Token);
        var isOnServer = true;
        try
        {
            Assert.Empty((await engine.PullAsync(CreateManifest(), timeout.Token)).Failures);
            Assert.Contains(objectId, store.ObjectIds);
            var countBeforeDelete = store.ObjectIds.Count;

            await DeleteFeatureAsync(objectId, timeout.Token);
            isOnServer = false;

            Assert.Empty((await engine.PullAsync(CreateManifest(), timeout.Token)).Failures);
            Assert.DoesNotContain(objectId, store.ObjectIds);
            Assert.Equal(countBeforeDelete - 1, store.ObjectIds.Count);
        }
        finally
        {
            if (isOnServer)
            {
                await DeleteFeatureAsync(objectId, CancellationToken.None);
            }
        }
    }

    private OfflinePackageManifest CreateManifest() => new()
    {
        PackageId = "offline-pull",
        Sources =
        [
            new OfflineSourceDescriptor
            {
                SourceId = "layer",
                Source = new SourceDescriptor
                {
                    Id = "layer",
                    Protocol = FeatureProtocolIds.GeoServicesFeatureService,
                    Locator = new SourceLocator
                    {
                        ServiceId = fixture.Options.ServiceName,
                        LayerId = fixture.Options.LayerId,
                    },
                },
            },
        ],
    };

    private async Task<long> AddFeatureAsync(CancellationToken cancellationToken)
    {
        var geometry = fixture.Options.FeatureServerEditGeometryJson;
        var response = await fixture.FeatureServerEditClient.AddFeaturesAsync(
            fixture.Options.ServiceName,
            fixture.Options.LayerId,
            [
                new()
                {
                    Attributes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                        fixture.Options.FeatureServerEditAddAttributesJson!)!,
                    Geometry = string.IsNullOrWhiteSpace(geometry) ? null : JsonSerializer.Deserialize<JsonElement>(geometry),
                },
            ],
            rollbackOnFailure: true,
            cancellationToken: cancellationToken);
        var added = Assert.Single(response.AddResults);
        Assert.True(added.Success, added.Error?.Description);
        return added.ObjectId!.Value;
    }

    private async Task DeleteFeatureAsync(long objectId, CancellationToken cancellationToken)
    {
        var response = await fixture.FeatureServerEditClient.DeleteFeaturesAsync(
            fixture.Options.ServiceName, fixture.Options.LayerId, [objectId], rollbackOnFailure: true, cancellationToken: cancellationToken);
        var deleted = Assert.Single(response.DeleteResults);
        Assert.True(deleted.Success, deleted.Error?.Description);
    }

    private sealed class LocalCopy : IOfflineFeatureStore, IOfflineChangeJournal, IOfflineSyncCheckpointStore
    {
        private readonly Dictionary<long, string> _refreshIds = [];

        public IReadOnlyCollection<long> ObjectIds => _refreshIds.Keys;

        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
        {
            foreach (var feature in page.Result.Features)
            {
                _refreshIds[long.Parse(feature.Id!, CultureInfo.InvariantCulture)] = page.RefreshId;
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
            string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>(_refreshIds
                .Where(entry => entry.Value != refreshId)
                .Select(entry => new OfflineFeatureKey { ObjectId = entry.Key })
                .ToArray());

        public Task DeleteFeaturesAsync(
            string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds,
            CancellationToken cancellationToken = default)
        {
            foreach (var objectId in objectIds)
            {
                _refreshIds.Remove(objectId);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetUnsentAsync(
            string packageId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>([]);

        public Task<IReadOnlyList<OfflineChangeJournalEntry>> GetPendingAsync(
            string packageId, int maxCount, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>([]);

        public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
            string packageId, string sourceId, CancellationToken cancellationToken = default)
            => Task.FromResult<OfflineSyncCheckpoint?>(null);

        public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task EnqueueAsync(OfflineChangeJournalEntry entry, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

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
