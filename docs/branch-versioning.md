---
type: guide
title: "Manage branch versions, edit sessions, reconcile, and post"
description: "Create branch versions, scope read and edit sessions with IAsyncDisposable handles, reconcile conflicts, and post changes onto DEFAULT using IHonuaVersionManagementClient."
tags: [versioning, geoservices, edits]
---
# Branch Versioning

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. GeoServices REST examples below are compatibility workflows.

`Honua.Sdk.GeoServices` provides `IHonuaVersionManagementClient` (`HonuaVersionManagementClient`) for
long-transaction branch versioning against Honua Server `VersionManagementServer` endpoints. The client
is NativeAOT- and trim-safe, using source-generated JSON serialization (`VersionManagementJsonContext`).

## Install and Register

Install `Honua.Sdk.GeoServices` (or the umbrella `Honua.Sdk` package) and register the version
management client in dependency injection:

```bash
dotnet add package Honua.Sdk.GeoServices
```

```csharp
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.VersionManagement;

builder.Services.AddHonuaVersionManagement(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.AccessTokenProvider = tokenProvider;
});
```

## Discover Service Capabilities and Versions

Inspect `VersionManagementServer` capabilities (attribute-level conflict detection, async reconcile,
async post) and list existing branch versions:

```csharp
var info = await versionClient.GetServiceInfoAsync("parcels", cancellationToken);
Console.WriteLine($"Default version: {info.DefaultVersionName} (async reconcile: {info.Capabilities.SupportsAsyncReconcile})");

var versions = await versionClient.ListVersionsAsync("parcels", cancellationToken);
var ownerVersions = await versionClient.GetVersionInfosAsync("parcels", ownerFilter: "alice", cancellationToken);
```

## Create, Alter, and Delete Branch Versions

Create an isolated branch version, update its metadata, and delete it when work is complete:

```csharp
var created = await versionClient.CreateVersionAsync(
    "parcels",
    new CreateVersionRequest
    {
        VersionName = "field-sprint-1",
        AccessPermission = VersionAccessLevel.Protected,
        Description = "Field parcel boundary revisions",
    },
    cancellationToken);

var versionGuid = created.VersionInfo.VersionGuid;
var target = new VersionTarget("parcels", versionGuid);

await versionClient.AlterVersionAsync(
    target,
    new AlterVersionRequest
    {
        VersionName = "field-sprint-1-ready",
        AccessPermission = VersionAccessLevel.Public,
        Description = "Ready for review and post",
    },
    cancellationToken);
```

When a branch is no longer needed, call `DeleteVersionAsync(serviceId, versionGuid)` or
`DeleteVersionByNameAsync(serviceId, versionName)`.

## Scoped Read and Edit Sessions

Use `BeginReadSessionAsync` and `BeginEditSessionAsync` to acquire a server branch lock and guarantee
cleanup through `IAsyncDisposable`. Both session handles expose `Moment` (the server branch
generation timestamp) and call `StopReadingAsync` / `StopEditingAsync` automatically on `await using`
exit.

```csharp
using Honua.Sdk.Abstractions.Features;

await using (var readSession = await versionClient.BeginReadSessionAsync("parcels", versionGuid, cancellationToken))
{
    Console.WriteLine($"Reading at branch moment {readSession.Moment}");
}

await using var editSession = await versionClient.BeginEditSessionAsync("parcels", versionGuid, cancellationToken);
await featureEdits.ApplyEditsAsync(
    new FeatureEditRequest
    {
        Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        Session = editSession.FeatureEdits,
        Updates = [update],
    },
    cancellationToken);
```

An edit without `Session` goes to the default version. The server applies each edit when it receives it, so there is
nothing to save at the end of the session. `FeatureServerEditRequest.GdbVersion` does the same for native edits, and
`FeatureServerQueryParams.GdbVersion` reads a version by name or GUID:

```csharp
using Honua.Sdk.GeoServices.FeatureServer.Models;

var page = await featureServer.QueryAsync(
    "parcels",
    layerId: 0,
    new FeatureServerQueryParams { Where = "1=1", GdbVersion = editSession.VersionGuid },
    cancellationToken);
```

Provider-neutral queries name a version with `VersionName`, and `AddFeaturesAsync`, `UpdateFeaturesAsync` and
`DeleteFeaturesAsync` with `FeatureServerEditOptions.GdbVersion`.

Only GeoServices REST can read or edit a version. gRPC, OGC API Features and WFS throw `NotSupportedException`
for a query with a `VersionName` and for an edit with a `Session`.

## Reconcile, Resolve Conflicts, and Post

`VersionEditSession` wraps `ReconcileAsync`, `InspectConflictsAsync`, `ResolveConflictsAsync`, and
`PostAsync` for the open session. You can also call those methods directly on
`IHonuaVersionManagementClient`.

```csharp
var reconcile = await editSession.ReconcileAsync(
    new ReconcileVersionRequest
    {
        ConflictResolution = VersionReconcilePolicy.VersionWins,
        ConflictDetection = VersionConflictDetection.ByAttribute,
        WithPost = false,
    },
    cancellationToken);

if (reconcile.HasConflicts)
{
    var conflicts = await editSession.InspectConflictsAsync(cancellationToken);
    var resolutions = conflicts.Conflicts
        .Select(c => new VersionConflictResolution
        {
            LayerId = c.LayerId,
            ObjectId = c.ObjectId,
            Choice = VersionConflictResolutionChoice.TakeVersion,
        })
        .ToList();

    var resolved = await editSession.ResolveConflictsAsync(resolutions, cancellationToken);
    if (!resolved.CanPost)
    {
        throw new InvalidOperationException("Conflicts remain unresolved.");
    }
}

var post = await editSession.PostAsync(cancellationToken);
Console.WriteLine($"Posted {post.AppliedChanges} changes onto DEFAULT.");
```

For large branches, start non-blocking jobs with `StartReconcileJobAsync` or `StartPostJobAsync` and
poll `GetJobStatusAsync(target, jobId, cancellationToken)` until `IsTerminal`. A failed job is an answer, not an
exception: its `Status` is `failed` and `Error` says why.

## Error Handling

GeoServices HTTP errors and HTTP 200 error envelopes throw `HonuaFeatureServerException` with
`StatusCode` and `GeoServicesErrorCode`. See [client behavior](client-behavior.md) for retry and
timeout guidance.

## Runnable Sample

Run the self-contained, zero-server console walkthrough in
[examples/Wave25GeospatialShowcase](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/Wave25GeospatialShowcase):

```bash
dotnet run --project examples/Wave25GeospatialShowcase/Wave25GeospatialShowcase.csproj
```
