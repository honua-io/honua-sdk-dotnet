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
  size and maximum feature count.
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
        },
    ],
};
```

Use `Honua.Sdk.Offline` when a process can run the orchestration engine:

```csharp
using Honua.Sdk.Offline;

var engine = new OfflineSyncEngine(
    [grpcClient, wfsClient],
    [grpcClient, wfsClient],
    new OfflineSyncStores(featureStore, changeJournal, checkpointStore)
    {
        StateStore = stateStore,
        ConflictStore = conflictStore,
        Options = new OfflineSyncEngineOptions
        {
            BatchSize = 50,
            MaxAttempts = 8,
            ConflictStrategy = OfflineConflictStrategy.ManualReview,
        },
    });

var result = await engine.SyncAsync(manifest, cancellationToken);
```

`SyncAsync` pushes pending local edits first, then pulls remote feature pages.
Hosts that need finer control can call `PushAsync(packageId)` and
`PullAsync(manifest)` separately. `services.AddHonuaOffline()` builds the engine from
every feature client registered in the container.

### One package, several protocols

The engine sends each query and edit to the client whose `ProviderName` is the
protocol of the source, whatever the registration order. A pull takes the protocol
from `SourceDescriptor.Protocol`. An edit takes it from
`OfflineChangeJournalEntry.Source.Protocol`; `SourceDescriptor.ToFeatureSource()`
sets it. When an edit names no protocol, `SyncAsync` uses the protocol of its source
in the manifest, and `PushAsync` infers it from the identifiers: `CollectionId` means
OGC API Features, `TypeName` means WFS, and `ServiceId` means gRPC or GeoServices
REST. When both of those are registered, `PushAsync` cannot choose.

The engine throws `HonuaConfigurationException` before it sends a request when a
source of the manifest or an unsent edit has no matching client, or more than one.
Every source in a manifest needs its own `SourceId`.

Edits carry an idempotency key whenever the edit client implements
`IHonuaIdempotentFeatureEditClient`, as the gRPC and GeoServices REST clients do.
The key stays the same until the server returns a result in which it did not apply the
edit, so the server applies the edit once even when its reply was lost. After such a
result the next send uses a new key, because a server can repeat a result to a known
key. An add keeps its key when the result has the general code 1000, a code that can
follow a commit such as 500, or no code, because the server may have stored it. When
the server answers the next send with code 1000 or no code again, the engine takes it
that nothing was stored, and sends the add again at once with a new key. This holds for
Honua Server, which reports an add that it may have stored in another way. Set
`RequireIdempotentEdits` to refuse clients that send no key.

A server forgets a key after some time, and Honua Server does so after 24 hours. Set
`IdempotencyKeyLifetime` to the time of your server. An add that the server may have
stored without confirming it goes to review after that time. Look for the feature on
the server, then return the add to pending or discard it. A server that stops while it
stores an add can forget the key sooner, and can then store the add twice.

### Complete push, safe pull

`PushAsync` claims batches of `BatchSize` edits until every edit has been tried
once. After 50 edits of one source in a row got no answer from the server, it returns
the remaining edits of that source to pending without counting an attempt, and goes on
with the other sources. An edit held because of an answer about its feature, such as a
lock or a missing permission, does not count towards those 50.

The next push sends the edits that got no answer after all others, the ones tried
longest ago first, so a group of edits that never gets an answer cannot keep the rest
from being sent. Edits of one feature always keep their order.

`PullAsync` reads every feature of a source, or `MaxFeatureCount` features when it
is set. `PageSize` only sets the size of one request. The engine counts the
features it receives and reports the source as failed when the server has more,
returns only features it already returned, or removes features while it is read.
Run the pull again after such a failure.

`PullAsync` leaves out every row whose feature has an unsent or failed edit, so the
local value stays until the edit is uploaded, resolved or discarded. Those rows count
toward `MaxFeatureCount` but not toward `StoredFeatureCount`.

After the last page, `PullAsync` removes every stored feature of the source that
this pull did not return, because the server deleted it or because it is outside
the extent, the filter or the first `MaxFeatureCount` features. A feature with an unsent or failed edit stays, and so does a
feature added locally until its add is uploaded or discarded. A pull that fails
removes nothing. When such an edit has no feature identifier, the
engine cannot tell which feature to keep, so it removes nothing until that edit
is sent or discarded. Give every local add an `Id` or `ObjectId`.
An update counts as identified when the pulled pages name its object ID field.

`IOfflineFeatureStore` carries this, so an implementation must:

- Record `OfflineFeaturePage.RefreshId` on every feature it adds or replaces in
  `SaveFeaturesAsync`.
- Return from `ListFeaturesOutsideRefreshAsync` every feature of the source whose
  recorded refresh identifier is different or missing, including local adds.
- Delete in `DeleteFeaturesAsync` every feature that matches one of the feature or
  object identifiers.

`OfflinePushResult.PendingChangeCount` is the number of edits still unsent after
the push, and `FailedChangeCount` is the number of failed edits that the journal
keeps. `OfflineSyncRunResult.Succeeded` is true only when nothing failed and
both counts are zero. In the sync state, `LastStartedAtUtc` is the start of the run
and `LastSucceededAtUtc` keeps the last successful run when a later run fails.

### Edit order

The engine sends edits to one feature strictly in the order they were enqueued.
While an earlier edit is held for retry, claimed by another run or in an
unresolved conflict, every later edit to that feature returns to pending and
waits, across batches and across runs. Edits to other features continue. The
wait ends when the earlier edit is uploaded, marked failed, resolved or discarded.

An update names its feature by `Id` or `ObjectId`, or by the attribute `OBJECTID` or
`FID` when both are empty. For the attribute, the engine reads the name of the object
ID field from the server once per push and sends the value as `ObjectId`. It refuses an
update that names no feature, because it cannot keep such an edit in order. Set
`ObjectId` when the object ID field has another name, or when the protocol does not
report one, as with OGC API Features and WFS. An add can hold its local identifier in
`Id` or `ObjectId`, or as a negative value of the attribute `OBJECTID` or `FID`.

`IOfflineChangeJournal` carries the order, so an implementation must:

- Return edits from `GetPendingAsync` and `GetUnsentAsync` in the order they were
  enqueued. An edit keeps its position after `MarkPendingAsync` and
  `MarkRetryAsync`.
- List every edit that has not been uploaded, marked failed or discarded in `GetUnsentAsync`,
  including claimed edits, edits held for retry and unresolved conflicts. This
  call does not claim anything.
- Replace the local identifier of an added feature with the one in the edit
  response, in the feature store and in every later edit, unsent or failed, with its `BaseFeatures`, in
  `MarkUploadedAsync`. When a pull has already stored the feature under that
  identifier, replace that copy with the local one, or delete it when the local one is
  deleted. When only the attribute `OBJECTID` or `FID` of an update holds the local
  identifier, set the new one and remove the attribute. The engine does the same in the
  later edits that it has already claimed. It changes no other attribute, so keep local
  identifiers out of the other `Attributes`.
- Store the value given to `StoreDeliveryAsync` as the `Delivery` of the edit, before the
  method returns, and change it nowhere else. Without it, a server can answer a retried
  edit with its earlier refusal, an add can be stored twice, and edits that never get an
  answer can keep later ones from being sent.
- Store the attempt count and retry time given to `MarkRetryAsync`, and leave them
  unchanged in `MarkPendingAsync`.
- Keep a conflict in `GetUnsentAsync`, but out of `GetPendingAsync`, until the host
  resolves it: `MarkPendingAsync` sends the edit again, `DiscardAsync` drops it.
  Clearing the copy in `IOfflineConflictStore` does not release the edits that wait
  behind it.
- Keep a failed edit with its content and the reason after `MarkFailedAsync`, out of
  `GetPendingAsync` and `GetUnsentAsync`, and list it in `GetFailedAsync` until
  `RetryFailedAsync` or `DiscardAsync`. `RetryFailedAsync` returns it to its original
  position with an attempt count of zero and no retry time.

### Changes on the server

Put the feature as it was before the edit into
`OfflineChangeJournalEntry.BaseFeatures` when you queue an update or a delete:

```csharp
await journal.EnqueueAsync(new OfflineChangeJournalEntry
{
    OperationId = Guid.NewGuid().ToString(),
    PackageId = packageId,
    SourceId = "parks",
    Source = source.ToFeatureSource(),
    OperationKind = OfflineEditOperationKind.Update,
    Feature = new FeatureEditFeature { ObjectId = 42, Attributes = editedFields },
    BaseFeatures = [storedPark],
});
```

When the feature has earlier unsent or failed edits, add their `BaseFeatures` as well.
Those edits may never be applied, so the server may still have any of these versions.

Before the engine sends the edit, it reads the feature from the server and compares
it with these versions:

- An update conflicts when an attribute or geometry that it changes has another
  value on the server than in every version, and not yet the edited value. Changes
  to other attributes stay, because an update sends only its own attributes.
- A delete conflicts when any attribute, or the geometry, has a value that no
  version has.
- An attribute that no version contains cannot be compared, and neither can the
  geometry in a delete when no version has one. Store the complete feature.
- An update conflicts when the feature is gone from the server. A delete of such a
  feature does not: a feature that is gone needs no delete.

`ManualReview` records the conflict with the current feature in
`OfflineConflictEnvelope.ServerFeature` and sends nothing. To keep the local edit,
add that `ServerFeature` to the `BaseFeatures` of the journal entry and return it to
pending. To drop it, call `DiscardAsync`. When the feature was deleted there is no
`ServerFeature`: to keep the local values, queue them as an add, then discard the
update. `ServerWins` drops the edit, and the
next pull stores the server's values. `ClientWins` sends the edit without this check.

An edit without a base is sent unchecked and the engine logs a warning. The check and
the write are two requests, and GeoServices REST, OGC API Features and WFS edits carry
no version, so a change made between those requests is overwritten. When you delete a
feature that has an earlier unsent edit, a value that the server calculates, such as
the time of the last edit, makes the delete conflict. Leave such fields out of the base.

### Failures

The engine classifies failures by exception type, failure kind and error code,
never by message text:

| Failure | Edit | Pull source |
|---|---|---|
| Outage: transport error, timeout, 408, 429, any 5xx, an answer that cannot be read, a redirect or the sign-in page of a network, or an unclassified failure that is not a client error | Held for retry without using up an attempt | Reported as retryable |
| Sign-in or permission missing for the whole request (401, 498, 499, 403, or 407 from a proxy) | Held for retry without using up an attempt | 401, 498 and 499 are reported as retryable, 403 and 407 as not retryable |
| The server answers the edit without accepting or refusing it, such as a locked feature, a 403 in the result of the edit, or an incomplete receipt | Held for retry, up to `MaxAttempts` | Reported as retryable |
| Conflict (409, 412, feature edit code 3002 or legacy 1004, or a change found on the server) | Follows `ConflictStrategy` | Reported as not retryable |
| The server does not have the feature of an update (404, feature edit code 1011 or legacy 1002, or a refusal other than for a permission or a lock, after which the engine cannot find the feature) | Goes to manual review under every `ConflictStrategy` when the edit has a base. Without one it is marked failed, and kept with its content | |
| Feature locked (423, feature edit code 3003 or legacy 1005) | Held for retry up to `MaxAttempts` | |
| Commit outcome unknown (feature edit code 3005 or legacy 1009) | Held for review as an unknown outcome | |
| The server refuses a delete for another reason than a permission or a lock, and the engine finds that the feature is gone | Done | |
| Any other rejection, such as 400, or 404 for the whole request | Marked failed, and kept with its content | Reported as not retryable |

An outage can last any time: the edits stay pending, each sync reports the outage in
`Push.Failures` and the number of edits it left in `PendingChangeCount`, and the
first sync after the outage and `RetryDelay` sends them. The exception is an add that
the server may already have stored. It goes to review at once when its client sends no
idempotency key, and otherwise when no send confirms it within `IdempotencyKeyLifetime`
of the first unclear one. A timeout, a lost reply and most 5xx answers leave this open;
a connection that was never made and a missing sign-in or permission do not. A device
that cannot reach the server for days therefore keeps its keyed adds queued, and sends
them when it is back.

An add without an idempotency key goes to review when the server may already have
stored it: the reply was lost, timed out or could not be read, the caller canceled
while the add was on its way, or the server answered 408 or any 5xx except 501 and 503.
It stays queued when the connection was never made or the server refused the request.

One rejected edit or failed source does not stop the others. An edit whose client
throws any other exception is held for retry with an attempt counted, or goes to review when it is an add
without an idempotency key. When the caller
cancels, the engine returns claimed edits to pending and throws
`OperationCanceledException`, also over gRPC. When the journal cannot release one
of those claims, the engine logs the error with event ID 1029 and releases the
others. The caller sees the cancellation or error that ended the push, or the
journal error when nothing else went wrong.

A pull that loses its connection or times out part way is retryable, whatever type
of exception reports it. So is a pull whose pages contradict each other, because the
data can change while it is read.

A pull fails when a source returns the same page twice in a row and gives neither
feature identifiers nor a total. Such a source may ignore the requested offset, and
the pull would never end.

A source that refuses an offset fails the pull at its second page. The rows of the
first page stay stored, no local row is deleted, and the next pull starts again. When
the server can send all rows of such a source in one answer, set both `PageSize` and
`MaxFeatureCount` to the number of rows, and the engine asks for no second page.

### Failed edits

An edit fails when the server refuses it, or when the server has answered it
`MaxAttempts` times without a decision. The reason then names the last answer. The engine does not send a failed edit again
and no pull replaces the local value. The application decides:

```csharp
foreach (var failed in await journal.GetFailedAsync(packageId))
{
    Console.WriteLine($"{failed.Edit.OperationKind} {failed.Edit.OperationId}: {failed.Reason}");
}

await journal.RetryFailedAsync(operationId); // The next sync sends the edit again.
await journal.DiscardAsync(operationId);     // The next pull stores the server's feature.
```

`DiscardAsync` also removes a pending edit, for example one that waits for a
permission that the user will not get. Do not call it while a sync is running.

OGC API Features and WFS deletes have no idempotency key. When the reply to such a
delete is lost, the server can refuse the next one because the feature is already
gone. The engine then looks for the feature, and records the delete as done when the
server does not have it.

A later edit of the same feature does not wait for a failed one. When you retry the
earlier edit after the later one was uploaded, its `BaseFeatures` make the engine
report a conflict instead of bringing back the old value. With `ClientWins`, or without
`BaseFeatures`, the earlier edit replaces the later value. When an add fails, later
edits of the new feature fail too, under every `ConflictStrategy`: retry the add first,
then those edits.

### Edit receipts

The engine records an upload only when the provider returns one successful
result per add, update and delete without item or batch errors.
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

HTTP 409 exceptions follow the same conflict strategy as item errors, except for a
client that sends idempotency keys: there, 409 for the whole request means that an
earlier request with the key may still be running, so the engine holds the edit and
sends it again without counting an attempt.
The engine marks invalid update and delete requests as failed
when the provider identifies the invalid argument. It treats an argument
error during an add as an incomplete receipt because the provider may
have already sent the insert. An invalid geometry is never sent, so it fails
an add too.
If a provider rejects a forced write under `ClientWins` with
`NotSupportedException`, the engine records the original conflict and
continues with the remaining changes.

When the reply to an add is lost, the server can already have the feature. Until the
next push gets the receipt, a pull stores that feature under its server identifier
next to the local one.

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

The client reads downloaded changes from the layer entries (`addFeatures`, `updateFeatures`, `deleteIds`), from their
`features` object (`adds`, `updates`, `deleteIds`), or from both, and delivers each change once. A reply whose changes it
cannot read raises `ReplicaSyncException`. Keep the generation that you have applied and pass it as `receivedServerGen`
to synchronize again from there; without it, the server continues after the reply that you could not read.

`ReplicaSyncClient` enforces a bounded response ceiling (`DefaultMaxResponseBytes = 64 MiB`,
configurable via constructor) and returns typed generation cursors (`ServerGen`) alongside layer
adds, updates, and deletes.

## Mobile adapter expectations

The mobile app should map its native store onto the SDK interfaces:

- GeoPackage or SQLite feature cache: `IOfflineFeatureStore`
- Local edit queue: `IOfflineChangeJournal`
- Time and feature count of the last complete pull: `IOfflineSyncCheckpointStore`
- Sync progress UI or diagnostics: `IOfflineSyncStateStore`
- Manual review queue: `IOfflineConflictStore`

The mobile app remains responsible for registering those adapters in MAUI,
placing native files, acquiring permissions, checking connectivity, and invoking
the sync runner from foreground or background workflows.
