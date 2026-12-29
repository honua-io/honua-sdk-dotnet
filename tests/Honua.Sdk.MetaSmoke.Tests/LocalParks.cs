// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.MetaSmoke.Tests;

internal sealed class LocalParks : IOfflineFeatureStore, IOfflineSyncCheckpointStore
{
    private readonly Dictionary<string, string> _refreshIds = [];

    public Dictionary<string, string> Names { get; } = [];

    public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
    {
        foreach (var feature in page.Result.Features)
        {
            Names[feature.Id!] = feature.Attributes["name"].GetString()!;
            _refreshIds[feature.Id!] = page.RefreshId;
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
        string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<OfflineFeatureKey>>(Names.Keys
            .Where(id => _refreshIds.GetValueOrDefault(id) != refreshId)
            .Select(id => new OfflineFeatureKey { Id = id })
            .ToArray());

    public Task DeleteFeaturesAsync(
        string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default)
    {
        foreach (var id in featureIds)
        {
            Names.Remove(id);
        }

        return Task.CompletedTask;
    }

    public Task<OfflineSyncCheckpoint?> GetCheckpointAsync(
        string packageId, string sourceId, CancellationToken cancellationToken = default)
        => Task.FromResult<OfflineSyncCheckpoint?>(null);

    public Task SaveCheckpointAsync(OfflineSyncCheckpoint checkpoint, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
