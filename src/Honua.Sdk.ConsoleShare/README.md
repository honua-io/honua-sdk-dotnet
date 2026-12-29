# Honua.Sdk.ConsoleShare

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

Browser-safe Console Share client and shared contracts for Honua Console hosts
(Blazor Web and optional .NET MAUI Blazor Hybrid). Wraps the server Console Share
access, public-link, and embed-token lifecycle surface so Console hosts consume
server-owned share contracts without duplicating DTOs.

## Install

Install directly when a host only needs Console Share access and link/embed
controls.

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.ConsoleShare/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.ConsoleShare
```

```csharp
using Honua.Sdk.ConsoleShare.Extensions;

builder.Services.AddHonuaConsoleShare(o =>
{
    o.BaseAddress = new Uri("https://your-honua-server");
    o.AccessTokenProvider = tokenProvider;
});
```

Use `IHonuaConsoleShareClient` to read how an item is shared, change its access
tier, check which dependencies would block a wider tier, create and revoke public
links, and turn on embedding and issue embed tokens. Use `IHonuaConsoleShareExportClient` (register with
`AddHonuaConsoleShareExport`) to manage scheduled Share export definitions and
runs and to read Share traffic projections. Use `IHonuaConsoleShareOpenDataClient`
(register with `AddHonuaConsoleShareOpenData`) to author open-data pages, evaluate
open-data eligibility, preview DCAT/data.json exports, drive STAC publish/unpublish,
and read the anonymous open-data, DCAT, Schema.org, and STAC projections. The share
contracts live in `Honua.Sdk.Abstractions` (namespace
`Honua.Sdk.Abstractions.Console.Share`) so browser and native hosts share one DTO set.

## REST surface

The client targets the share routes of one dataset, map or app, under
`/api/v1/console/content/{id}/share`.

| SDK method | HTTP contract |
|---|---|
| `GetShareAsync` | `GET /api/v1/console/content/{id}/share` |
| `UpdateAccessAsync` | `PUT /api/v1/console/content/{id}/share/access` |
| `GetDependencyClosureAsync` | `GET /api/v1/console/content/{id}/share/dependencies` |
| `ListPublicLinksAsync` | `GET /api/v1/console/content/{id}/share/link` |
| `CreatePublicLinkAsync` | `POST /api/v1/console/content/{id}/share/link` |
| `RevokePublicLinkAsync` | `DELETE /api/v1/console/content/{id}/share/link/{tokenId}` |
| `UpdateEmbedAsync` | `PUT /api/v1/console/content/{id}/share/embed` |
| `CreateEmbedTokenAsync` | `POST /api/v1/console/content/{id}/share/embed` |

The server cannot revoke one embed token: a token ends when its lifetime does, or
when `UpdateEmbedAsync` turns embedding off.

`IHonuaConsoleShareExportClient` targets the Share export and traffic admin
surface under `/api/v1/admin/share`.

| SDK method | HTTP contract |
|---|---|
| `ListExportDefinitionsAsync` | `GET /api/v1/admin/share/exports` |
| `CreateExportDefinitionAsync` | `POST /api/v1/admin/share/exports` |
| `GetExportDefinitionAsync` | `GET /api/v1/admin/share/exports/{exportId}` |
| `UpdateExportDefinitionAsync` | `PUT /api/v1/admin/share/exports/{exportId}` |
| `DeleteExportDefinitionAsync` | `DELETE /api/v1/admin/share/exports/{exportId}` |
| `TriggerExportAsync` | `POST /api/v1/admin/share/exports/{exportId}/trigger` |
| `PauseExportAsync` | `POST /api/v1/admin/share/exports/{exportId}/pause` |
| `ResumeExportAsync` | `POST /api/v1/admin/share/exports/{exportId}/resume` |
| `ListExportRunsAsync` | `GET /api/v1/admin/share/exports/{exportId}/runs` |
| `GetExportRunAsync` | `GET /api/v1/admin/share/exports/{exportId}/runs/{runId}` |
| `GetTrafficSummaryAsync` | `GET /api/v1/admin/share/traffic` |
| `GetTrafficSeriesAsync` | `GET /api/v1/admin/share/traffic/series` |
| `GetItemTrafficSummaryAsync` | `GET /api/v1/admin/services/{serviceName}/layers/{layerId}/share/traffic` |
| `GetItemTrafficSeriesAsync` | `GET /api/v1/admin/services/{serviceName}/layers/{layerId}/share/traffic/series` |

`IHonuaConsoleShareOpenDataClient` targets the authenticated open-data publication
surface under `/api/v1/console/content/{id}/open-data` and the anonymous open-data
read surface under `/api/v1/open-data`.

| SDK method | HTTP contract |
|---|---|
| `GetPageAsync` | `GET /api/v1/console/content/{id}/open-data` |
| `UpdatePageAsync` | `PUT /api/v1/console/content/{id}/open-data` |
| `GetEligibilityAsync` | `GET /api/v1/console/content/{id}/open-data/eligibility` |
| `PreviewDcatAsync` | `GET /api/v1/console/content/{id}/open-data/dcat` |
| `GetStacPublicationAsync` | `GET /api/v1/console/content/{id}/open-data/stac` |
| `PublishStacAsync` | `POST /api/v1/console/content/{id}/open-data/stac/publish` |
| `UnpublishStacAsync` | `DELETE /api/v1/console/content/{id}/open-data/stac` |
| `GetPublicDatasetAsync` | `GET /api/v1/open-data/datasets/{id}` |
| `GetPublicDataJsonAsync` | `GET /api/v1/open-data/datasets/{id}/data.json` |
| `GetPublicSchemaOrgAsync` | `GET /api/v1/open-data/datasets/{id}/schema.org` |
| `GetPublicStacCatalogAsync` | `GET /api/v1/open-data/stac` |
| `GetPublicStacCollectionAsync` | `GET /api/v1/open-data/stac/collections/{collectionId}` |
| `GetPublicStacItemAsync` | `GET /api/v1/open-data/stac/collections/{collectionId}/items/{itemId}` |

The authenticated open-data endpoints and the anonymous dataset read return data
inside the server's `{ "success", "data", ... }` envelope; the client unwraps the
`data` payload. The anonymous data.json, Schema.org, and STAC reads return
standards-shaped documents directly.

The share routes use the same envelope. All request and response bodies resolve
through a source-generated JSON context, so serialization is trimming/AOT-safe.

```csharp
using Honua.Sdk.Abstractions.Console.Share;

var detail = await share.GetShareAsync(itemId, cancellationToken);
if (detail.AccessTier != HonuaConsoleShareAccessTier.PublicIndexed)
{
    var closure = await share.GetDependencyClosureAsync(itemId, HonuaConsoleShareAccessTier.PublicIndexed, cancellationToken);
    if (closure.IsCompatible)
    {
        await share.UpdateAccessAsync(
            itemId, new HonuaShareAccessUpdate { AccessTier = HonuaConsoleShareAccessTier.PublicIndexed }, cancellationToken);
    }
}

var link = await share.CreatePublicLinkAsync(itemId, cancellationToken: cancellationToken);
Console.WriteLine(link.Token); // The server returns the token only once.
```

## Errors

Non-success HTTP statuses throw `HonuaHttpException` (preserving
`StatusCode`, `ProblemDetails`, and the raw `ResponseBody`) — including
anonymous/forbidden states surfaced as `401`/`403` problem documents. A reply that
reports `success: false` throws it too, and a successful reply whose body does
not satisfy the contract throws it with the `InvalidResponse` kind.

## Scope

This package wraps the Console Share access, public-link, and embed-token
lifecycle surface, the Share export-definition / export-run and Share-traffic
admin surface, and the open-data / DCAT / STAC publication surface (authenticated
page authoring, eligibility, DCAT preview, and STAC publish/unpublish, plus the
anonymous open-data, DCAT, Schema.org, and STAC read projections).

## Documentation

- [Console client contracts](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/console-client-contracts.md)
- [Client behavior](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/client-behavior.md)
- [Browser / WASM support](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/browser-wasm-support.md)
