---
type: guide
title: "Print maps, render static images, query temporal history, H3, and WebSocket streams"
description: "Export print layouts, build and fetch static map images, inspect temporal history and rollbacks, run H3 spatial aggregations, and subscribe to live WebSocket feature streams."
tags: [printing, static-map, temporal, h3, streaming, websockets]
---
# Printing, Static Maps, Temporal History, H3, and WebSocket Streams

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes.

This guide covers five high-level SDK workflows across `Honua.Sdk.GeoServices` and
`Honua.Sdk.OgcFeatures`, all opt-in through the umbrella `Honua.Sdk` options (`UsePrinting`,
`UseStaticMap`, `UseTemporal`, `UseFeatureStream`) or registered per package.

## Register Clients in Dependency Injection

```csharp
using Honua.Sdk;

builder.Services.AddHonua(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.ApiKey = apiKey;
    options.UsePrinting = true;
    options.UseStaticMap = true;
    options.UseTemporal = true;
    options.UseFeatureStream = true;
    options.UseGeoServices = true;
});
```

You can also register each client independently with `AddHonuaPrinting`, `AddHonuaStaticMap`,
`AddHonuaTemporal`, and `AddHonuaFeatureStream`.

## Map Printing (`IHonuaPrintingClient`)

`IHonuaPrintingClient` (in `Honua.Sdk.GeoServices.Printing`) supports service discovery, layout
template listing, synchronous exports (`ExportMapAsync` / `ExportMapFileAsync`), and asynchronous
job submission with bounded polling (`SubmitJobAsync` -> `WaitForJobAsync` -> `GetJobResultAsync`
-> `DownloadOutputFileAsync`).

```csharp
using Honua.Sdk.GeoServices.Printing;

var templates = await printingClient.ListTemplatesAsync(cancellationToken);

var request = new PrintMapRequest
{
    Map = new PrintMapDefinition
    {
        MapOptions = new PrintMapOptions
        {
            Extent = new PrintMapExtent
            {
                Xmin = -122.5,
                Ymin = 37.7,
                Xmax = -122.3,
                Ymax = 37.9,
                SpatialReference = new PrintSpatialReference { Wkid = 4326 },
            },
        },
        OperationalLayers =
        [
            new PrintOperationalLayer
            {
                Id = "parcels-0",
                Title = "Parcels",
                Url = "https://your-honua-server.example/rest/services/parcels/MapServer/0",
                Opacity = 0.85,
                Visibility = true,
            },
        ],
        ExportOptions = new PrintExportOptions { Dpi = 150, OutputSize = [1200, 900] },
        LayoutOptions = new PrintLayoutOptions { TitleText = "Parcel Report", ShowLegend = true },
    },
    Format = PrintOutputFormat.Pdf,
    LayoutTemplate = PrintLayoutTemplates.LetterAnsiALandscape,
};

var exportResult = await printingClient.ExportMapAsync(request, cancellationToken);
Console.WriteLine($"Exported artifact URL: {exportResult.OutputUrl}");

// Or download the binary artifact directly (always dispose PrintOutputFile):
using var artifact = await printingClient.ExportMapFileAsync(request, cancellationToken);
Console.WriteLine($"{artifact.FileName}: {artifact.ContentLength} bytes ({artifact.ContentType})");
```

## Static Map Images (`IHonuaStaticMapClient`)

`IHonuaStaticMapClient` (in `Honua.Sdk.GeoServices.StaticMap`) validates dimensions, markers, paths,
and filters, builds canonical `/static/{serviceId}/...` URLs via `BuildUrl`, and downloads bounded
raster images via `GetMapAsync`.

```csharp
using Honua.Sdk.GeoServices.StaticMap;

var staticRequest = new StaticMapRequest
{
    ServiceId = "parcels",
    Center = new StaticMapCenter(-122.4194, 37.7749, Zoom: 12),
    Width = 800,
    Height = 600,
    Format = StaticMapFormat.Png,
    Dpi = 150,
    LayerIds = [0, 2],
    Markers = [new StaticMapMarker(-122.42, 37.78, "#FF0000")],
    Filter = "status = 'open'",
};

var imageUrl = staticMapClient.BuildUrl(staticRequest);
using var image = await staticMapClient.GetMapAsync(staticRequest, cancellationToken);
Console.WriteLine($"Rendered {imageUrl} -> {image.Bytes.Length} bytes ({image.ContentType})");
```

Use `Bounds = new StaticMapBounds(minLon, minLat, maxLon, maxLat)` instead of `Center` to frame an
exact bounding box (antimeridian-crossing extents are supported).

## Temporal History, Diffs, Timelines, and Rollback (`IHonuaTemporalClient`)

`IHonuaTemporalClient` (in `Honua.Sdk.OgcFeatures.Temporal`) provides point-in-time reads,
classified diffs between checkpoints, per-feature revision timelines, and two-step governed
rollbacks (plan first, then execute as a forward corrective job).

```csharp
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Models;

var caps = await temporalClient.GetCapabilitiesAsync("parcels", layerId: 0, cancellationToken);

var snapshot = await temporalClient.QueryAsOfAsync(
    "parcels",
    layerId: 0,
    new TemporalAsOfRequest { Generation = 15, Limit = 50 },
    cancellationToken);

var diff = await temporalClient.DiffAsync(
    "parcels",
    layerId: 0,
    new TemporalDiffRequest
    {
        From = TemporalCheckpoint.ForGeneration(10),
        To = TemporalCheckpoint.ForNamed("release-2"),
        Limit = 25,
    },
    cancellationToken);

var timeline = await temporalClient.GetFeatureTimelineAsync(
    "parcels",
    layerId: 0,
    new TemporalTimelineRequest { FeatureId = 101, Limit = 10 },
    cancellationToken);

var rollbackPlan = await temporalClient.PlanRollbackAsync(
    "parcels",
    layerId: 0,
    new TemporalRollbackPlanRequest { Checkpoint = TemporalCheckpoint.ForGeneration(12) },
    cancellationToken);

if (rollbackPlan.State == "Supported")
{
    var job = await temporalClient.ExecuteRollbackAsync(
        "parcels",
        layerId: 0,
        new TemporalRollbackExecuteRequest
        {
            Checkpoint = TemporalCheckpoint.ForGeneration(12),
            Approved = true,
            Reason = "Restore verified parcel snapshot",
        },
        cancellationToken);
    Console.WriteLine($"Rollback job {job.JobId}: {job.Status}");
}
```

`QueryAsOfAsync` returns at most `Limit` feature states: 1,000 when you set none, and never more than 10,000. The server
has no next page for it, so check `MayBeIncomplete` before you treat a result as the whole layer.

## H3 Hexagonal Spatial Aggregation (`QueryH3Async`)

H3 cell aggregation is available on both OGC API Features (`IHonuaOgcFeaturesClient.QueryH3Async`)
and GeoServices FeatureServer (`IHonuaFeatureServerClient.QueryH3Async`), with resolution validation
(`0` through `15`).

```csharp
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;

// OGC API Features (/ogc/features/collections/{collectionId}/h3)
var ogcCells = await ogcFeaturesClient.QueryH3Async("parcels", resolution: 7, cancellationToken);

// GeoServices FeatureServer (/rest/services/{serviceId}/FeatureServer/{layerId}/queryH3)
var fsCells = await featureServerClient.QueryH3Async(
    "parcels",
    layerId: 0,
    new FeatureServerH3Params
    {
        Resolution = 6,
        Where = "status = 'open'",
        KRingDistance = 2,
        OutStatistics = """[{"statisticType":"sum","onStatisticField":"val","outStatisticFieldName":"total_value"}]""",
    },
    cancellationToken);
```

When a FeatureServer H3 query URL exceeds the GET length threshold, the client falls back to a POST
form request automatically. The aggregation always reads the default version: Honua Server refuses `gdbVersion` on `queryH3`.

## WebSocket Feature Streams (`HonuaFeatureStreamClient`)

`HonuaFeatureStreamClient` (in `Honua.Sdk.OgcFeatures.Streaming`) implements
`IHonuaFeatureStreamClient` over `/api/v1/streaming/features` with CQL2 subscription filters,
sequence numbers, resume tokens, heartbeats, backpressure controls, and HTTPS/WSS enforcement for
authenticated non-loopback connections.

```csharp
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;

await using var streamClient = new HonuaFeatureStreamClient(new HonuaFeatureStreamClientOptions
{
    BaseAddress = new Uri("https://your-honua-server.example"),
    ApiKey = apiKey,
});

var openParcels = new FeatureStreamSubscribeRequest
{
    SubscriptionId = "open-parcels",
    Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
    Filter = "status = 'open'",
};

await streamClient.ConnectAsync(
    new FeatureStreamConnectRequest { ClientId = "ops-worker-1", Subscriptions = [openParcels] },
    cancellationToken);

await foreach (var featureEvent in streamClient.SubscribeAsync(openParcels, cancellationToken))
{
    Console.WriteLine($"#{featureEvent.SequenceNumber} {featureEvent.Kind} {featureEvent.FeatureId}");
}
```

A subscription passed to `ConnectAsync` or `ReconnectAsync` starts at once. Its events are kept until `SubscribeAsync`
is called with the same `SubscriptionId`, so read every subscription you pass: with the default `Wait` mode, one that
nobody reads holds up the others once its buffer is full.

`FeatureStreamBackpressureOptions.Mode` decides what happens when events arrive faster than you read them:

| Mode | When the buffer is full |
| --- | --- |
| `Wait` (default) | The connection stops reading until there is room. |
| `Reject` | The subscription fails with the error code `buffer-overflow` after its buffered events. Resume from the last `ResumeToken`. |
| `DropOldest`, `DropNewest` | An event is dropped, and the next one you read has the count in `DroppedEventCount`. |

The client asks a quiet server for a heartbeat after half of `HeartbeatTimeout`, or after
`FeatureStreamConnectRequest.HeartbeatInterval` when that is shorter. A server that sends nothing for
`HeartbeatTimeout` fails the connection with the error code `heartbeat-timeout`, and subscriptions then reconnect and
resume as after any lost connection.

`SequenceNumber` and `SequenceToken` name a stored change and rise across reconnects. To start again after the last
change you processed, pass either one as `StartAfterSequenceNumber` or `StartAfterSequenceToken`. `EventId` is for logs only.
Without either, a stream starts at the newest change, also when the connection is lost before the first change arrives.

When the server can no longer replay from that place, it sends an `Error` event with the details `retention` and then the
current rows as `Insert` events without a sequence. Call `Reset` on a duplicate filter that you keep, because a restored
database can continue with lower sequence numbers. A connection lost before the last row makes the client ask for all rows again.
The server cannot send the current rows to a subscription with a `Filter`, `Bbox` or `TimeFilter`, or to a user who may read only some rows: it sends an `Error` event with the
details `invalid-subscription` and no changes. Read the layer again and start a subscription without a stored place.

`ConnectAsync` and `ReconnectAsync` replace the current connection. Running readers subscribe again on the new one and
continue after their last change. `Heartbeat.ResumeToken` and the token of the connection never pass a change that a reader
has received and not taken yet. They are empty while a reader has unread rows of a snapshot, because only a new
snapshot brings those back. One token cannot name the places of several subscriptions: when they start at different
places, store the `ResumeToken` of the last change of each one and pass it as its `StartAfterSequenceToken`. The resume token of `ReconnectAsync` applies only to the `Subscriptions` in the same request.

Pair `HonuaFeatureStreamClient` with `FeatureStreamEventBuffer` (in `Honua.Sdk.Abstractions`) to
reject duplicate or stale sequences and persist the latest resume token for `ReconnectAsync`.

## Runnable Samples

- Printing, StaticMap, Temporal, H3, and WebSocket stream setup:
  [examples/Wave25GeospatialShowcase](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/Wave25GeospatialShowcase)
- Deterministic feature-stream event buffering and resume projection:
  [examples/RealtimeWorker](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/RealtimeWorker)
