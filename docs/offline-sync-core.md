---
type: concept
title: "Offline sync core"
description: "How the abstractions package models disconnected work and replica sync, and which pieces a field application has to supply itself."
resource: "honua://capability/fieldops.offline-sync"
tags: [offline, sync, field]
---
# Offline sync core

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

`Honua.Sdk.Abstractions` (through its `Honua.Sdk.Offline.Abstractions`
namespace) and `Honua.Sdk.Offline` provide the reusable, platform-neutral
offline sync surface for .NET consumers.

The SDK owns:

- Offline package manifests and source descriptors.
- Sync state, source checkpoints, retry checkpoints, and conflict envelopes.
- Local feature store, change journal, checkpoint store, conflict store, and
  sync runner interfaces.
- Bounded pull planning by source, extent, where clause, output fields, page
  size, maximum feature count, and last sync token.
- Push, pull, replay, checkpoint, conflict reporting, cancellation, and
  retryable failure handling over `IHonuaFeatureQueryClient` and
  `IHonuaFeatureEditClient`.

The SDK does not own rendering, map display, MAUI registration, OS background
execution, device permissions, camera or location acquisition, native file
placement, SQLite, or GeoPackage implementation details. Mobile and desktop
hosts provide adapters for the storage interfaces and decide when to schedule
sync runs.

## Package layout

Use the `Honua.Sdk.Offline.Abstractions` namespace from the
`Honua.Sdk.Abstractions` package anywhere contracts must cross an application
boundary, including browser-safe consumers:

```csharp
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

var manifest = new OfflinePackageManifest
{
    PackageId = "oahu-parks",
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
            Where = "status = 'open'",
            FilterLanguage = FeatureFilterLanguage.Cql2Text,
            OutFields = ["name", "status"],
            PageSize = 500,
            MaxFeatureCount = 10_000,
            LastSyncToken = "server-token",
        },
    ],
};
```

Use `Honua.Sdk.Offline` when a process can run the orchestration engine:

```csharp
using Honua.Sdk.Offline;

var engine = new OfflineSyncEngine(
    queryClient,
    editClient,
    featureStore,
    changeJournal,
    checkpointStore,
    new OfflineSyncEngineOptions
    {
        BatchSize = 50,
        MaxAttempts = 8,
        ConflictStrategy = OfflineConflictStrategy.ManualReview,
    },
    stateStore,
    conflictStore);

var result = await engine.SyncAsync(manifest, cancellationToken);
```

`SyncAsync` pushes pending local edits first, then pulls remote feature pages.
Hosts that need finer control can call `PushAsync(packageId)` and
`PullAsync(manifest)` separately.

The engine records an upload only when the provider returns one successful
result per add, update, patch and delete without item or batch errors.
When a provider returns delete IDs, they must match the requested IDs,
including duplicates. The order can differ. If every delete result includes
an `ObjectId`, the engine compares numeric values, so `0042` and `42` match.
For string receipts, leading zeros remain significant.

The engine retries incomplete receipts and unknown commits unless the
operation added a feature without an idempotency key. An unkeyed add may
have committed even if the provider reports a batch error alongside a
successful insert. The engine records these uncertain adds as conflicts
for manual review under every conflict strategy. Check the server for the
feature before retrying the add.

The journal records each conflict before the optional conflict store
receives a copy. If that copy fails or is canceled, `PushAsync` propagates
the error and releases the remaining claims. The journal keeps the conflict
so the next push skips that edit.

HTTP 409 exceptions follow the same conflict strategy as item errors.
The engine marks invalid update, patch and delete requests as failed
when the provider identifies the invalid argument. It treats an argument
error during an add as an incomplete receipt because the provider may
have already sent the insert.
If a provider rejects a forced write under `ClientWins` with
`NotSupportedException`, the engine records the original conflict and
continues with the remaining changes.

## GeoServices Replica Sync (`ReplicaSyncClient`)

When targeting FeatureServer replica endpoints (`createReplica`, `extractChanges`,
`synchronizeReplica`, and `unRegisterReplica`), use `ReplicaSyncClient` (`IReplicaSyncClient`) from
`Honua.Sdk.Offline`:

```csharp
using Honua.Sdk.Offline;

var replicaClient = new ReplicaSyncClient(httpClient);
var replica = await replicaClient.CreateReplicaAsync("assets", "field-tablet-1", layerIds: [0, 2], cancellationToken);
var changes = await replicaClient.ExtractChangesAsync("assets", replica.ReplicaId, cancellationToken);
```

`ReplicaSyncClient` enforces a bounded response ceiling (`DefaultMaxResponseBytes = 64 MiB`,
configurable via constructor) and returns typed generation cursors (`ServerGen`) alongside layer
adds, updates, and deletes.

## Mobile adapter expectations

The mobile app should map its native store onto the SDK interfaces:

- GeoPackage or SQLite feature cache: `IOfflineFeatureStore`
- Local edit queue: `IOfflineChangeJournal`
- Replica/server generation cursors: `IOfflineSyncCheckpointStore`
- Sync progress UI or diagnostics: `IOfflineSyncStateStore`
- Manual review queue: `IOfflineConflictStore`

The mobile app remains responsible for registering those adapters in MAUI,
placing native files, acquiring permissions, checking connectivity, and invoking
the sync runner from foreground or background workflows.
