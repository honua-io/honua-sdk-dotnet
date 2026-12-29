---
type: guide
title: "Read and write features"
description: "Reads and writes are separate SDK surfaces with different guarantees. How to perform edits, and what the server enforces on the way through."
resource: "honua://capability/editing.featureserver-edits"
tags: [features, edits, applyedits]
---
# Feature Edits

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

Feature reads and feature writes are separate SDK surfaces. Read/query clients
implement `IHonuaFeatureQueryClient`; edit-capable clients implement
`IHonuaFeatureEditClient`.

## Shared Edit Abstraction

Use `IHonuaFeatureEditClient` from `Honua.Sdk.Abstractions` when application
code should apply edits without depending directly on one protocol package.

```csharp
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

IHonuaFeatureEditClient edits = featureEditClients
    .Single(c => c.ProviderName == "geoservices-featureserver");

var result = await edits.ApplyEditsAsync(new FeatureEditRequest
{
    Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
    Adds =
    [
        new FeatureEditFeature
        {
            Attributes = new Dictionary<string, JsonElement>
            {
                ["name"] = JsonSerializer.SerializeToElement("New Park"),
                ["status"] = JsonSerializer.SerializeToElement("open"),
            },
        }
    ],
    RollbackOnFailure = true,
}, ct);
```

The shared response preserves individual edit results, provider object IDs,
per-feature errors and top-level batch errors. `Succeeded` checks the reported
results. To confirm that the provider acknowledged every edit, also compare
the result count for each operation with the corresponding request count.
For deletes, check that any returned IDs match the requested IDs, including
duplicates.

`FeatureEditResult.Outcome` says what is known about each edit:

| Outcome | Meaning | Safe to send again |
| --- | --- | --- |
| `Succeeded` | The server applied the edit. | Not needed |
| `Rejected` | The server refused the edit. | After correcting it |
| `Unknown` | The edit was sent, but no answer shows whether it was applied. `Error.CommitUnknown` is set. | Check the server first |
| `NotSent` | The edit never reached the server. `Error.NotSent` is set. | Yes |

The WFS adapter confirms edits from matching operation receipts, matching
inserted feature IDs or an exact transaction summary count. Missing evidence,
duplicate operation handles and explicit unknown commit states set
`FeatureEditError.CommitUnknown`. Check server state before resending an
insert that may have committed. Each update result has the `ObjectId` of the edit, or the one read from its
resource identifier when that is the type name and a number, such as `topp.parcels.12`.

## Sending an Edit Again Safely

The gRPC and GeoServices REST clients implement `IHonuaIdempotentFeatureEditClient`. Pass a new key for each edit to
`ApplyIdempotentEditsAsync()` and reuse that key when you send the same edit again: the server applies it once and
returns the first receipt. Both clients also send a keyed edit again by themselves after a transient failure, for
example a lost reply. When no attempt gets an answer, the exception has `FailureReceipt.WriteMayHaveCommitted` set, also
when the server refuses a later attempt. `ApplyEditsAsync()` sends no key and never sends an edit twice.

## Updates Change Only What You Send

An entry in `FeatureEditRequest.Updates` changes the attributes it lists, and the geometry when it has one. Everything
else on the feature stays as it is. The rule is the same over gRPC, GeoServices REST, OGC API Features and WFS.

- An attribute that is not in `Attributes` keeps its value. An attribute set to JSON null is cleared.
- `Geometry` left unset keeps the geometry. `Geometry` set to JSON null clears it over OGC API Features and WFS.
  gRPC and GeoServices REST have no way to clear a geometry, so that update raises `NotSupportedException` before the
  call.
- An attribute value that is itself a JSON object replaces the stored value. Members you leave out are gone.
  OGC API Features merges objects, so for such an update the client first reads the stored feature and then removes the
  members you left out. It sends the version it read as `If-Match` when the server gives one, and starts again when
  another write came first. After three attempts the result is `Rejected` with code 412. A null inside the object cannot
  be stored this way, so that update raises `NotSupportedException` before the call. A null inside an array can.
- `PatchItemAsync()` on the native OGC API Features client sends your JSON Merge Patch unchanged, so there an object is
  merged into the stored one.

The shared types have no operation that replaces a whole feature. To replace one, and erase whatever the new version
leaves out, call `IHonuaOgcFeaturesEditClient.ReplaceItemAsync()` on the native OGC API Features client.

## Current Provider Support

| Provider | Shared edit support | Native edit support |
|----------|---------------------|---------------------|
| gRPC | Yes, via `IHonuaFeatureEditClient` | Yes, via `IHonuaGrpcClient.ApplyEditsAsync()` |
| GeoServices FeatureServer | Yes, via `IHonuaFeatureEditClient` | Yes, via `IHonuaFeatureServerEditClient.ApplyEditsAsync()` plus add/update/delete convenience methods |
| WFS | Yes, via `IHonuaFeatureEditClient` | Yes, via `IHonuaWfsTransactionClient.TransactionAsync()` |
| OGC API Features | Yes, via `IHonuaFeatureEditClient` | Yes, via `IHonuaOgcFeaturesEditClient.CreateItemAsync()`/`ReplaceItemAsync()`/`DeleteItemAsync()` and `IHonuaOgcFeaturesPatchClient.PatchItemAsync()` |
| Admin | Not applicable | Admin has control-plane mutations, not data-plane feature edits |

Select from `IEnumerable<IHonuaFeatureEditClient>` and inspect
`EditCapabilities` before attempting a write. Unsupported feature providers
return `SupportsAdds`, `SupportsUpdates`, and `SupportsDeletes` as `false`,
populate `UnsupportedReason`, and throw `NotSupportedException` from
`ApplyEditsAsync`.

Check `EditCapabilities.SupportsValidateOnly` before requesting a dry run.
GeoServices FeatureServer, gRPC, OGC API Features and WFS-T reject shared
requests with `ValidateOnly = true` by throwing `NotSupportedException` before
sending any edits. This also applies to edits with an idempotency key.

## Shared Attachment Abstraction

Use `IHonuaFeatureAttachmentClient` when application code needs provider-neutral
feature attachment operations. The shared contract supports listing attachment
metadata, downloading attachment streams, adding attachment content, updating
attachment content or metadata, and deleting attachments.

```csharp
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

IHonuaFeatureAttachmentClient attachments = attachmentClients
    .Single(c => c.ProviderName == "geoservices-featureserver");

var listed = await attachments.ListAttachmentsAsync(new FeatureAttachmentListRequest
{
    Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
    ObjectId = 42,
}, ct);

await using var file = File.OpenRead("photo.jpg");
var addResult = await attachments.AddAttachmentAsync(new FeatureAttachmentAddRequest
{
    Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
    ObjectId = 42,
    Name = "photo.jpg",
    ContentType = "image/jpeg",
    Content = file,
    Keywords = "field",
}, ct);
```

Dispose downloaded `FeatureAttachmentContent.Content` streams when finished. A download returns the
stored bytes unchanged; an error reported by the server, including one sent with HTTP 200, raises
`HonuaFeatureServerException` with the server's code and message.

| Provider | Shared attachment support | Native attachment support |
|----------|---------------------------|---------------------------|
| gRPC | Registered as unsupported via `IHonuaFeatureAttachmentClient` | Attachment RPCs are not exposed yet |
| GeoServices FeatureServer | Yes, via `IHonuaFeatureAttachmentClient` | Yes, via FeatureServer attachment endpoints |
| WFS | Registered as unsupported via `IHonuaFeatureAttachmentClient` | WFS does not expose attachment operations |
| OGC API Features | Registered as unsupported via `IHonuaFeatureAttachmentClient` | Not defined by this SDK surface |
| Admin | Not applicable | Admin has control-plane mutations, not data-plane feature attachments |

Select from `IEnumerable<IHonuaFeatureAttachmentClient>` and inspect
`AttachmentCapabilities` before attempting attachment operations. Unsupported
providers return all operation flags as `false`, populate `UnsupportedReason`,
and throw `NotSupportedException` from attachment methods.

## gRPC Notes

The gRPC shared adapter maps:

- `FeatureEditRequest.Source.ServiceId` and `LayerId` to the native
  `ApplyEditsRequest`.
- `Adds` and `Updates` to native feature payloads with JSON attributes and GeoServices
  JSON geometry objects.
- `DeleteObjectIds` and numeric `DeleteIds` to native delete object IDs.
- Native per-feature edit errors to shared `FeatureEditResult.Error` values.

Attribute values arrive exactly as given. JSON objects and arrays are sent as JSON text, unchanged. A number uses
the 64-bit integer or double field when that field holds it exactly, and the decimal field otherwise. A number that
none of them can hold, or a native attribute of an unsupported .NET type, raises `NotSupportedException` before the
call.

gRPC updates and deletes require numeric feature IDs or object IDs. Non-numeric
IDs fail locally with `ArgumentException` before a remote call.

## GeoServices FeatureServer Notes

The FeatureServer shared adapter maps:

- `FeatureEditRequest.Source.ServiceId` and `LayerId` to
  `/rest/services/{serviceId}/FeatureServer/{layerId}/applyEdits`.
- `Adds` and `Updates` to GeoServices feature JSON payloads with `attributes`
  and optional `geometry`. A GeoJSON geometry is converted to GeoServices JSON in
  WGS 84 longitude and latitude. GeoServices JSON is sent unchanged. A GeoJSON
  geometry collection raises `NotSupportedException`, and malformed GeoJSON raises
  `ArgumentException`, before the edit is sent. The native `ApplyEditsAsync` does the same.
- `DeleteObjectIds` and numeric `DeleteIds` to GeoServices `deletes`.
- GeoServices per-feature edit errors to shared `FeatureEditResult.Error`
  values.

Native callers can use `ApplyEditsAsync`, `AddFeaturesAsync`,
`UpdateFeaturesAsync`, and `DeleteFeaturesAsync` on
`IHonuaFeatureServerEditClient`. Use `GetEditCapabilitiesAsync(serviceId, layerId)`
to inspect layer capabilities parsed from FeatureServer layer metadata before
attempting writes.

FeatureServer updates require the layer object ID field in each update
payload. When using the shared abstraction, the SDK injects the object ID field
from layer metadata when `FeatureEditFeature.ObjectId` or a numeric `Id` is
provided. If attributes already contain that field, every case variation of
the field name must identify the same integer. A mismatch raises
`ArgumentException` before the client submits the batch.

## OGC API Features Notes

The OGC API Features shared adapter maps:

- `FeatureEditRequest.Source.CollectionId` to
  `/ogc/features/collections/{collectionId}/items`.
- `Adds` to `POST` GeoJSON feature payloads.
- `Updates` to `PATCH /items/{featureId}` with
  `application/merge-patch+json` RFC 7396 JSON Merge Patch payloads, using
  `FeatureEditFeature.Id` or `ObjectId`.
- `DeleteIds` and numeric `DeleteObjectIds` to `DELETE /items/{featureId}`.
- OGC problem details and HTTP errors to shared `FeatureEditResult.Error`
  values.

OGC API Features writes are item-level operations, not server-side edit
batches. Multi-operation shared edit requests must set
`RollbackOnFailure = false`; rollback-on-failure batches are rejected locally.

The adapter sends the items one at a time. An HTTP error is recorded for its
item and the next item is sent; 502 and 504 are recorded as `Unknown`. When the
connection is lost, the item in flight is `Unknown`, the items after it are
`NotSent`, and the call returns the results. If the connection cannot be opened
for the first item, nothing was sent and the call raises the error. Cancelling
the call raises `FeatureEditCanceledException`, an `OperationCanceledException` whose `Response` has the result of
every edit: those already answered, `Unknown` for the item in flight and `NotSent` for the rest.

A new feature gets its ID from the response body, or from the `Location` header
when the body has none. If the server sends neither, the outcome is `Unknown`,
because the feature exists but its ID is not known.
