# Honua.Sdk.Offline

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

Provider-neutral offline sync engine. Pulls feature pages from any
`IHonuaFeatureQueryClient`, applies queued edits through `IHonuaFeatureEditClient`,
and tracks conflicts, checkpoints, retries, and state through the storage
contracts in the `Honua.Sdk.Offline.Abstractions` namespace, shipped by
[`Honua.Sdk.Abstractions`](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/src/Honua.Sdk.Abstractions/README.md).

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.Offline/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.Offline
```

## Quick usage

```csharp
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;

// Bring the feature clients of every protocol in the package (gRPC, WFS, OGC API Features, ...)
// plus the storage adapters from your host (SQLite, IndexedDB, in-memory, ...).
IHonuaFeatureQueryClient[] queryClients = [/* from your provider packages */];
IHonuaFeatureEditClient[] editClients = [/* from your provider packages */];
IOfflineFeatureStore featureStore = /* host-provided */;
IOfflineChangeJournal changeJournal = /* host-provided */;
IOfflineSyncCheckpointStore checkpoints = /* host-provided */;

var engine = new OfflineSyncEngine(
    queryClients,
    editClients,
    new OfflineSyncStores(featureStore, changeJournal, checkpoints));

var manifest = new OfflinePackageManifest
{
    PackageId = "field-pkg-1",
    Sources = [/* OfflineSourceDescriptor entries */],
};

OfflinePushResult pushed = await engine.PushAsync(manifest.PackageId, cancellationToken);
OfflinePullResult pulled = await engine.PullAsync(manifest, cancellationToken);
OfflineSyncRunResult run = await engine.SyncAsync(manifest, cancellationToken);
```

## Replica delta downloads

Use `ReplicaSyncClient` for server-driven replica changes. The FeatureServer
service must advertise `syncEnabled`, and the deployment must grant the
`fieldops.offline-sync` entitlement for replica synchronization and upload.
Provider-neutral query and edit synchronization can run independently.
A synchronization
downloads changes and advances the server's delivery cursor. The returned
`ServerGen` describes that delivery; it does not mean the changes were applied
to your local store.

Pass the generation already applied locally as `receivedServerGen`. Apply all
`LayerChanges` (including `DeleteIds` tombstones) and persist the returned
generation together with those changes in your local transaction. If local
application fails, retry with the preceding applied generation so the server
can redeliver that window even if its stored cursor has advanced.

```csharp
// Begin with the generation of the replica snapshot stored locally.
long appliedGeneration = /* load the local replica checkpoint */;
SynchronizeResult delivery;
do
{
    delivery = await replicaClient.SynchronizeReplicaAsync(
        serviceId, replicaId, receivedServerGen: appliedGeneration,
        cancellationToken: cancellationToken);

    // In one local transaction: apply adds/updates/deletes from LayerChanges,
    // then save delivery.ServerGen as the checkpoint. Commit before continuing.
    await ApplyAndCheckpointAsync(delivery.LayerChanges, delivery.ServerGen, cancellationToken);
    appliedGeneration = delivery.ServerGen;
} while (delivery.ExceededTransferLimit);
```

`ExceededTransferLimit` means another delivery remains. `LayerServerGens`
retains the generations delivered for individual layers. `ExtractChangesAsync`
also exposes this metadata; after applying an extract, pass its delivered
generation to synchronization and apply that synchronization's changes too,
since remote edits may arrive between the two requests.

## Upload an offline update for manual review

For an existing downloaded feature, submit its numeric object ID and edits using
the same replica that downloaded it. Persist a unique upload key with the
queued edit and reuse it when retrying that exact payload.

```csharp
IReplicaUpdateClient uploader = new ReplicaSyncClient(httpClient);
var result = await uploader.UploadUpdateAsync(new ReplicaUpdateRequest
{
    ServiceId = serviceId,
    ReplicaId = replicaId,
    BaseGeneration = snapshot.ServerGen,
    LayerId = layerId,
    UploadId = persistedUploadId,
    Feature = editedFeature,
}, cancellationToken);
```

Set `ObjectIdField` to the layer's published object ID field when it differs from `objectid`.

A null `ConflictId` confirms the server applied the edit. Persist a returned
conflict ID for manual review. Serialize access to the replica and defer downloads
while an edit is pending. Persist the first attempt time before sending. After an
ambiguous response, use the original authenticated subject and retry the exact
payload and key within the server’s receipt
retention window (24 hours by default). After expiry, or when
`ReplicaSyncException.IsBaselineMismatch` is true, retain the payload and key for
operator reconciliation.

## Documentation

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Offline sync core](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/offline-sync-core.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)
