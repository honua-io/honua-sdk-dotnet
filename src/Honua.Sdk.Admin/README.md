# Honua.Sdk.Admin

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

REST client for the Honua Admin API: service settings, secure database
connections, published layers, styles, identity providers, RBAC, users,
license, observability, deploy plans, alert rules, feature-event replay, and
streaming subscriber operations. Also ships the portal-style Catalog client
and the GeoServices-compatible Geocoding client.

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.Admin/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.Admin
```

## Quick usage

```csharp
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Extensions;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaAdmin(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var client = provider.GetRequiredService<IHonuaAdminClient>();

var compatibility = await client.CheckCompatibilityAsync(cancellationToken);
var summaries = await client.ListServicesAsync(cancellationToken);
foreach (var service in summaries)
{
    var settings = await client.GetServiceSettingsAsync(service.ServiceName, cancellationToken);
    Console.WriteLine($"{service.ServiceName}: {string.Join(',', settings.EnabledProtocols)}");
}
```

For application code, prefer the narrow sub-interface that matches the
workflow instead of depending on the aggregate `IHonuaAdminClient`.
`AddHonuaAdmin` registers all sub-interfaces against the same underlying
`HonuaAdminClient`.

```csharp
using Honua.Sdk.Admin.Models;

var users = provider.GetRequiredService<IHonuaAdminUsersClient>();
var permissions = await users.GetEffectivePermissionsAsync(
    "user-operator",
    cancellationToken);

var alerts = provider.GetRequiredService<IHonuaAdminAlertsClient>();
var rules = await alerts.ListAlertRulesAsync(
    serviceId: "parcels",
    layerId: 1,
    cancellationToken);

var events = provider.GetRequiredService<IHonuaAdminFeatureEventsClient>();
var replay = await events.ReplayFeatureEventsAsync(
    new FeatureEventReplayQuery { Cursor = 1001, Limit = 100 },
    cancellationToken);
```

## Folder management

`IHonuaAdminFoldersClient` lists empty Folders, creates and updates Folders,
deletes empty Folders, and moves logical Services between a Folder and Root.
Each mutation requires the ETag of the reviewed catalog snapshot and returns
the next ETag. A stale snapshot or a non-empty delete retains the standard
`HonuaAdminApiException` response; refresh and review before trying again.

```csharp
using Honua.Sdk.Admin.Models;

var folders = provider.GetRequiredService<IHonuaAdminFoldersClient>();
var (catalog, etag) = await folders.ListFoldersAsync(cancellationToken: cancellationToken);
var (folder, createdETag) = await folders.CreateFolderAsync(
    new CreateFolderRequest { Name = "Survey", Title = "Field survey" },
    new FolderMutationOptions { IfMatch = etag ?? throw new InvalidOperationException("Missing catalog ETag.") },
    cancellationToken);
var movedETag = await folders.MoveServiceAsync(
    "logical-parcels", new MoveServiceRequest { FolderId = folder.Metadata.Id },
    new FolderMutationOptions { IfMatch = createdETag ?? throw new InvalidOperationException("Missing catalog ETag.") },
    cancellationToken);
```

Omit the namespace for unscoped operations; supply it consistently for a
Folder and its Services to select the same server-resolved namespace. An omitted
`UpdateFolderRequest.Title` preserves the title; `new OptionalString(null)`
clears it. `MoveServiceRequest.FolderId = null` selects Root. On publishing,
`PublishLayerRequest.FolderId` defaults to preserving membership,
`new OptionalString(null)` selects Root, and
`new OptionalString(folder.Metadata.Id)` selects a Folder. `Namespace` is
forwarded in the publishing body. `PublicName` is an immutable public Service
name, separate from its logical identity and display title. Existing root-only
responses remain valid when the optional organization fields are absent.

## GeoServices/migration import lifecycle

Discover a GeoServices REST service, queue a single-layer import, and wait for it to
reach a terminal status without ever risking a duplicate import on retry:

```csharp
using Honua.Sdk.Admin.Models;

var admin = provider.GetRequiredService<IHonuaAdminClient>();

var discovered = await admin.DiscoverGeoservicesServiceAsync(new GeoservicesDiscoverRequest
{
    ServiceUrl = "https://gis.example.com/gis/rest/services/Parcels/FeatureServer",
    Credentials = new GeoservicesCredentialDescriptor
    {
        Mode = "token",
        AccessTokenSecretReference = "secret://gis/token"
    }
});

var job = await admin.StartGeoservicesImportAsync(new GeoservicesStartImportRequest
{
    ServiceUrl = discovered.ServiceUrl,
    LayerId = discovered.Layers[0].Id,
    TableName = "parcels",
    TargetSrid = 4326,
    AutoPublish = true
});

// Reconnects to the job by polling status only; safe to call again after a
// client restart because it never re-invokes StartGeoservicesImportAsync.
var terminal = await admin.WaitForGeoservicesImportJobAsync(job.JobId);

if (terminal.Status is GeoservicesImportStatus.NeedsReview)
{
    var findings = terminal.ReconciliationArtifact!.Reasons;
    Console.WriteLine($"Import needs review: {string.Join("; ", findings)}");
}
```

Import several dependency-ordered layers as one resumable batch, and poll its
rolled-up status plus per-child job ids:

```csharp
var batch = await admin.StartMigrationBatchAsync(new MigrationBatchStartRequest
{
    SourceKind = "geoservices-rest",
    Layers =
    [
        new MigrationBatchLayerSpec
        {
            SourceResourceId = "res:parcels",
            ServiceUrl = discovered.ServiceUrl,
            LayerId = 0,
            TableName = "parcels"
        },
        new MigrationBatchLayerSpec
        {
            SourceResourceId = "res:zoning",
            ServiceUrl = discovered.ServiceUrl,
            LayerId = 1,
            TableName = "zoning",
            DependsOn = ["res:parcels"]
        }
    ]
});

var status = await admin.GetMigrationBatchAsync(batch.BatchId);
foreach (var child in status.Children)
{
    Console.WriteLine($"{child.SourceResourceId}: {child.Status} (job {child.JobId})");
}
```

Independently, retrieve a migration run's signed reconciliation scorecard once
the run (recorded separately by the migration engine) completes:

```csharp
var scorecard = await admin.GetMigrationRunReconciliationScorecardAsync(runId);
Console.WriteLine($"Data reconciliation verdict: {scorecard.Verdict}");
```

## Console control-plane contracts

The Admin package includes the stable Console P0 control-plane surface used by
Blazor Web and MAUI hosts:

| Workflow | Interface |
|---|---|
| Service, layer, protocol, connection, style, manifest, deploy, and compatibility operations | `IHonuaAdminClient` or the existing narrow service-specific interfaces |
| Route guard roles and permission grants | `IHonuaAdminRolesClient` |
| User list, role assignment, deprovisioning, and effective permissions | `IHonuaAdminUsersClient` |
| Alert zones and alert rules | `IHonuaAdminAlertsClient` |
| Feature-change replay pages | `IHonuaAdminFeatureEventsClient` |
| Streaming subscriber list and disconnect | `IHonuaAdminStreamingOperationsClient` |
| Operate status, ops health, findings, autonomy, proposals, and timeline events | `IHonuaAdminOpsClient` |

Most Admin endpoints use the server's `ApiResponse<T>` envelope and are
unwrapped before returning typed SDK models. Table discovery returns raw
`TableDiscoveryResponse`, and feature-event replay returns raw
`FeatureEventReplayResponse`, because those current server endpoints are not
envelope-wrapped. Admin requests are emitted as camelCase JSON, while response
binding is case-insensitive so the server's current PascalCase replay payload
(`Events`, `NextCursor`, `HasMore`, and event fields) binds to
`FeatureEventReplayResponse`. Non-success HTTP statuses throw
`HonuaAdminApiException`; successful responses that fail the expected contract
throw `HonuaAdminOperationException`.

### Catalog and Geocoding

```csharp
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Geocoding;

services.AddHonuaCatalog(o => o.BaseAddress = new Uri("https://your-honua-server"));
services.AddHonuaGeocoding(o => o.BaseAddress = new Uri("https://your-honua-server"));

var catalog = provider.GetRequiredService<IHonuaCatalogClient>();
var hits = await catalog.SearchAsync(
    new CatalogQueryOptions { Query = "parcels", Limit = 25 },
    cancellationToken);

var geocoder = provider.GetRequiredService<IHonuaGeocodingClient>();
var candidates = await geocoder.ForwardGeocodeAsync(
    "1600 Amphitheatre Pkwy, Mountain View, CA",
    options: null,
    cancellationToken);
```

### Raster import (write/output)

`IHonuaAdminRasterImportClient` (part of `IHonuaAdminClient`) uploads a raster into
PostGIS via the admin import endpoint. This is the write half of the raster
geoprocessing round-trip; the read half is the read-only `IHonuaRasterDataClient`
(`ReadWindowAsync`) in `Honua.Sdk.GeoServices`.

```csharp
var admin = provider.GetRequiredService<IHonuaAdminClient>();

await using var tiff = File.OpenRead("output.tif");
var result = await admin.ImportRasterAsync(new RasterImportRequest
{
    Content = tiff,
    FileName = "output.tif",
    LayerId = 7,
    Name = "GP result",
    Srid = 4326,
}, cancellationToken);

var formats = await admin.GetSupportedRasterFormatsAsync(cancellationToken);
```

## Server compatibility

`IHonuaAdminClient.CheckCompatibilityAsync` reports whether the connected Honua
Server matches this SDK baseline. See
[compatibility.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/compatibility.md)
for the policy and supported version matrix.

## Documentation

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Console client contracts](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/console-client-contracts.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Metadata catalog parity](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/metadata-catalog-parity.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)

### Publishing an editable layer

Set both the storage mode and capabilities when publishing a layer intended for
edits. Leaving either option null omits it and preserves the server default.

```csharp
var layer = await admin.PublishLayerAsync(connectionId, new PublishLayerRequest
{
    Schema = "public",
    Table = "parcels",
    LayerName = "Parcels",
    StorageMode = "managed",
    Capabilities = ["Query", "Create", "Update", "Delete"]
}, cancellationToken);
```

The server validates storage modes and capability combinations. A large table is
published by a background job: `PublishLayerAsync` polls it (`PollOptions` sets the
interval and timeout), returns the published layer when it completes and throws
`HonuaAdminOperationException` when it fails or is cancelled. `GetLayerPublishJobAsync`
reads a job's progress. The returned `LayerId` (`StorageLayerId`) addresses the
layer on the admin layer routes and is its OGC API Features collection id;
`ServiceLayerIndex` addresses it within its service for gRPC, FeatureServer and
`UpdateLayerMetadataAsync`.

Catalog discovery
uses service and FeatureServer routes by default; groups, saved source descriptors
and metadata-only filters require the legacy metadata-resource API and propagate
server errors when unsupported.

### Managing API keys

Use `IHonuaAdminApiKeysClient` (registered by `AddHonuaAdmin`) to list key metadata,
create, rotate or revoke a key, replace its referrer/IP restrictions
(`UpdateApiKeyRestrictionsAsync`) and read the permissions the server applies
(`GetApiKeyEffectivePermissionsAsync`). Creation accepts permission grants, a kind
(`AdminApiKeyKinds.Standard` or `AdminApiKeyKinds.Agent`), an optional expiration,
and optional referrer/IP restrictions. `CreateApiKeyAsync` and `RotateApiKeyAsync`
return `AdminApiKeySecretResponse.Key` once; store it securely and keep it out of
logs. Other responses contain metadata only, including the key's `Kind`. Failures
throw `HonuaAdminApiException`, whose `StatusCode` tells a refused call (403) from an
unavailable server (503).

```csharp
var created = await apiKeys.CreateApiKeyAsync(new CreateAdminApiKeyRequest
{
    Name = "map-reader",
    Permissions = ["read:parcels/0"]
}, cancellationToken);
// Deliver created.Key through your application's secure secret handoff.
await apiKeys.RevokeApiKeyAsync(created.ApiKey.Id, cancellationToken);
```

### Operational control plane (`IHonuaAdminOpsClient`)

Use `IHonuaAdminOpsClient` (registered by `AddHonuaAdmin` and inherited by
`IHonuaAdminClient`) to read server-authoritative operational status, ops-health
snapshots and history, deterministic findings, graduated autonomy policies and
kill-switch settings, governed operation proposals, and operational timeline
events. Every endpoint on this surface binds directly to the server's raw JSON
wire payloads (no `ApiResponse<T>` envelope) using the source-generated
`HonuaAdminJsonContext`.

```csharp
var ops = provider.GetRequiredService<IHonuaAdminOpsClient>();

var status = await ops.GetOperateStatusAsync(cancellationToken);
var health = await ops.GetOpsHealthAsync(cancellationToken);
var history = await ops.GetOpsHealthHistoryAsync(
    new OpsHealthHistoryQuery { Window = "6h", Resolution = "5m", PerReplica = false },
    cancellationToken);

var findings = await ops.ListFindingsAsync(cancellationToken);
var proposed = await ops.ProposeFindingActionAsync("finding-1", cancellationToken: cancellationToken);

var review = await ops.GetProposalApprovalReviewAsync(proposed.ProposalId!, cancellationToken);
var approved = await ops.ApproveProposalAsync(
    proposed.ProposalId!,
    review.Review.Capability,
    cancellationToken);
```

Cross-SDK scope decision: this operational control-plane client ships in
`Honua.Sdk.Admin` (.NET) first because `honua-console` is the primary consumer
retiring its local Operate route shims. Parity clients for `honua-sdk-js` and
`honua-sdk-python` are scheduled as follow-up work for 2026.2.
