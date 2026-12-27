---
type: guide
title: "Skill draft: offline sync and safe feature edits"
description: "Handle HTTP 200 partial failures from FeatureServer ApplyEditsAsync and run durable offline sync with JsonFileOfflineSyncStore and OfflineSyncEngine."
tags: [agent-skills, offline, sync, edits]
---
# Offline Sync and Safe Feature Edits

Status: **draft** (compiled with `TreatWarningsAsErrors`/`IsAotCompatible` and
executed against a mock `HttpMessageHandler`). Targets `7.0.0` / `net11.0`.

## Safe edits and HTTP 200 partial-failure handling

GeoServices `applyEdits` can return **HTTP 200** while rejecting individual
features. Always inspect `AddResults`, `UpdateResults`, and `DeleteResults`.

```csharp
using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;

using var http = new HttpClient { BaseAddress = new Uri("https://demo.honua.io/") };
var fs = new HonuaFeatureServerClient(http);
var response = await fs.ApplyEditsAsync("maui-parcels", 1, new FeatureServerEditRequest
{
    Adds = [new FeatureServerFeature
    {
        Attributes = new Dictionary<string, JsonElement> { ["tmk_txt"] = JsonElement.Parse("\"237004999\""), ["taxacres"] = JsonElement.Parse("1.25") },
    }],
    Updates = [new FeatureServerFeature
    {
        Attributes = new Dictionary<string, JsonElement> { ["OBJECTID"] = JsonElement.Parse("42"), ["taxacres"] = JsonElement.Parse("2.5") },
    }],
    RollbackOnFailure = false,
    IdempotencyKey = "skill-draft-edit-1",
}, ct);

var failed = response.AddResults.Concat(response.UpdateResults).Concat(response.DeleteResults).Where(r => !r.Success).ToArray();
Console.WriteLine($"failed={failed.Length}, firstError={failed.FirstOrDefault()?.Error?.Description}");
```

## Durable offline sync (`JsonFileOfflineSyncStore` + `OfflineSyncEngine`)

```csharp
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.Offline;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.Offline.Storage;

using var store = new JsonFileOfflineSyncStore(storePath);
var source = new SourceDescriptor
{
    Id = "maui-parcels",
    Protocol = FeatureProtocolIds.GeoServicesFeatureService,
    Locator = new SourceLocator { ServiceId = "maui-parcels", LayerId = 1 },
};
await store.EnqueueAsync(new OfflineChangeJournalEntry
{
    OperationId = "op-add-1",
    PackageId = "field-pkg-1",
    SourceId = "maui-parcels",
    Source = source.ToFeatureSource(),
    OperationKind = OfflineEditOperationKind.Add,
    Feature = new FeatureEditFeature
    {
        ObjectId = -1,
        Attributes = new Dictionary<string, JsonElement> { ["tmk_txt"] = JsonElement.Parse("\"237005001\"") },
    },
}, ct);

var engine = new OfflineSyncEngine([fs], [fs], store.CreateStores());
var manifest = new OfflinePackageManifest
{
    PackageId = "field-pkg-1",
    Sources = [new OfflineSourceDescriptor { SourceId = "maui-parcels", Source = source }],
};
var run = await engine.SyncAsync(manifest, ct);
Console.WriteLine($"ok={run.Succeeded}, pushed={run.Push.Succeeded}, pulled={run.Pull.StoredFeatureCount}");
```

## Common traps

- **Use `FeatureProtocolIds.GeoServicesFeatureService`**, not bare `"geoservices"`.
- **HTTP 200 does not mean every edit succeeded.** Check every result item.
- **Set `IdempotencyKey` on `FeatureServerEditRequest`** before retrying writes.
- **Dispose `JsonFileOfflineSyncStore`** so file locks and pending writes flush.
