---
type: guide
title: "Query MapServer, WMS, and WMTS compatibility services"
description: "Render images, identify and find features, read legends, and fetch tiles over GeoServices MapServer, OGC WMS 1.3.0/1.1.1, and OGC WMTS 1.0.0."
tags: [mapserver, wms, wmts, compatibility, geoservices, ogc]
---
# MapServer, WMS, and WMTS Compatibility Clients

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. MapServer, WMS, and WMTS examples below are compatibility workflows.

Honua exposes established GIS map-rendering and tile protocols alongside its native gRPC and
cloud-native surfaces. All three compatibility clients are NativeAOT- and trim-safe:

- `Honua.Sdk.GeoServices`: `IHonuaMapServerClient` (`HonuaMapServerClient`) for GeoServices REST
  `MapServer` (`export`, `identify`, `find`, `legend`, `tile`).
- `Honua.Sdk.OgcFeatures`: `IHonuaWmsClient` (`HonuaWmsClient`) for OGC WMS 1.3.0 / 1.1.1
  (`GetCapabilities`, `GetMap`, `GetFeatureInfo`) and `IHonuaWmtsClient` (`HonuaWmtsClient`) for
  OGC WMTS 1.0.0 (`GetCapabilities`, `GetTile`).

## Install and Register

```bash
dotnet add package Honua.Sdk.GeoServices
dotnet add package Honua.Sdk.OgcFeatures
```

```csharp
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.OgcFeatures.Wms.Extensions;
using Honua.Sdk.OgcFeatures.Wmts.Extensions;

var serverUri = new Uri("https://your-honua-server.example");

builder.Services.AddHonuaMapServer(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
builder.Services.AddHonuaWms(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
builder.Services.AddHonuaWmts(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
```

## GeoServices MapServer (`IHonuaMapServerClient`)

```csharp
using Honua.Sdk.GeoServices.MapServer;

var info = await mapServerClient.GetServiceInfoAsync("parcels", cancellationToken);

var exported = await mapServerClient.ExportMapAsync(
    "parcels",
    new MapServerExportRequest
    {
        BoundingBox = "-122.5,37.7,-122.3,37.8",
        Width = 512,
        Height = 512,
    },
    cancellationToken);

var identified = await mapServerClient.IdentifyAsync(
    "parcels",
    new MapServerIdentifyRequest
    {
        Geometry = "-122.4,37.75",
        MapExtent = "-122.5,37.7,-122.3,37.8",
        ImageDisplay = "512,512,96",
    },
    cancellationToken);

var found = await mapServerClient.FindAsync(
    "parcels",
    new MapServerFindRequest
    {
        SearchText = "Harbor",
        LayerIds = [0],
        SearchFields = ["OWNER"],
    },
    cancellationToken);

var legend = await mapServerClient.GetLegendAsync("parcels", new MapServerLegendRequest { Size = 24 }, cancellationToken);
var tile = await mapServerClient.GetTileAsync("parcels", new MapServerTileRequest { Z = 2, Y = 1, X = 3 }, cancellationToken);
```

## OGC WMS 1.3.0 / 1.1.1 (`IHonuaWmsClient`)

`HonuaWmsClient` parses WMS XML capabilities safely (DTD processing is prohibited to guard against
XXE), resolves inherited layer properties (queryability, CRS lists, styles, bounding boxes),
renders images with `GetMapAsync`, and queries attributes with `GetFeatureInfoAsync`.

```csharp
using Honua.Sdk.OgcFeatures.Wms;

var capabilities = await wmsClient.GetCapabilitiesAsync("parcels", cancellationToken: cancellationToken);

var mapImage = await wmsClient.GetMapAsync(
    "parcels",
    new WmsGetMapRequest
    {
        Layers = ["parcels"],
        BoundingBox = "-13636000,4538000,-13614000,4552000",
        Width = 256,
        Height = 256,
    },
    cancellationToken);

var featureInfo = await wmsClient.GetFeatureInfoAsync(
    "parcels",
    new WmsGetFeatureInfoRequest
    {
        Layers = ["parcels"],
        BoundingBox = "-13636000,4538000,-13614000,4552000",
        Width = 256,
        Height = 256,
        Column = 128,
        Row = 64,
    },
    cancellationToken);
```

Set `Styles`, `Time` and `CqlFilter` to the values of the map, so that the answer is about what the map shows.

OGC `ServiceExceptionReport` payloads raise `HonuaOwsException` with `ExceptionCode`.

## OGC WMTS 1.0.0 (`IHonuaWmtsClient`)

`HonuaWmtsClient` reads WMTS 1.0.0 capabilities (layers and `TileMatrixSet` pyramids) and fetches
cached tiles via `GetTileAsync`:

```csharp
using Honua.Sdk.OgcFeatures.Wmts;

var wmtsCaps = await wmtsClient.GetCapabilitiesAsync("basemap", cancellationToken);
var tile = await wmtsClient.GetTileAsync(
    "basemap",
    new WmtsGetTileRequest
    {
        Layer = "basemap",
        TileMatrixSet = "WebMercatorQuad",
        TileMatrix = "0",
        TileRow = 0,
        TileCol = 0,
    },
    cancellationToken);
```

OGC OWS exception reports raise `HonuaOwsException` with `ExceptionCode` and `Locator`.

## Runnable Sample

See MapServer, WMS, and WMTS running against in-process mock handlers in
[examples/Wave25GeospatialShowcase](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/Wave25GeospatialShowcase):

```bash
dotnet run --project examples/Wave25GeospatialShowcase/Wave25GeospatialShowcase.csproj
```
