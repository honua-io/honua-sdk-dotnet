// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Offline.Abstractions;
using Microsoft.Extensions.Logging;

namespace Honua.Sdk.Offline;

/// <summary>Groups the local stores and optional runtime collaborators required by <see cref="OfflineSyncEngine"/>.</summary>
public sealed class OfflineSyncStores
{
    /// <summary>Creates a store bundle with the three required offline persistence stores.</summary>
    public OfflineSyncStores(
        IOfflineFeatureStore featureStore,
        IOfflineChangeJournal changeJournal,
        IOfflineSyncCheckpointStore checkpointStore)
    {
        FeatureStore = featureStore ?? throw new ArgumentNullException(nameof(featureStore));
        ChangeJournal = changeJournal ?? throw new ArgumentNullException(nameof(changeJournal));
        CheckpointStore = checkpointStore ?? throw new ArgumentNullException(nameof(checkpointStore));
    }

    /// <summary>Local feature store persisted on the device or host.</summary>
    public IOfflineFeatureStore FeatureStore { get; }

    /// <summary>Local change journal recording pending edits.</summary>
    public IOfflineChangeJournal ChangeJournal { get; }

    /// <summary>Checkpoint store tracking per-layer sync cursors.</summary>
    public IOfflineSyncCheckpointStore CheckpointStore { get; }

    /// <summary>Optional sync state store tracking lifecycle transitions.</summary>
    public IOfflineSyncStateStore? StateStore { get; init; }

    /// <summary>Optional conflict store persisting unresolved sync conflicts.</summary>
    public IOfflineConflictStore? ConflictStore { get; init; }

    /// <summary>Optional sync engine options; defaults are applied when omitted.</summary>
    public OfflineSyncEngineOptions? Options { get; init; }

    /// <summary>Optional replica sync client enabling incremental delta pulls when a source checkpoint has a replica id and generation.</summary>
    public IReplicaSyncClient? ReplicaClient { get; init; }

    /// <summary>Optional logger for sync phases and failure diagnostics.</summary>
    public ILogger<OfflineSyncEngine>? Logger { get; init; }
}
