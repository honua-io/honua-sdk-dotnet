---
type: guide
title: "Skill draft: connect and query FeatureServer and OGC Features"
description: "Query GeoServices FeatureServer layers and OGC API Features collections with AOT-safe Honua.Sdk 7.0.0 (net11.0) clients."
tags: [agent-skills, geoservices, ogc-features, query]
---
# Connect and Query (GeoServices & OGC Features)

Status: **draft** (compiled with `TreatWarningsAsErrors`/`IsAotCompatible` and
executed against a mock `HttpMessageHandler`). Targets `7.0.0` / `net11.0`.

## GeoServices FeatureServer

```csharp
using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;

using var http = new HttpClient { BaseAddress = new Uri("https://demo.honua.io/") };
var fs = new HonuaFeatureServerClient(http);

var layer = await fs.GetLayerInfoAsync("maui-parcels", 1, ct);
var total = await fs.QueryCountAsync("maui-parcels", 1, new FeatureServerQueryParams { Where = "taxacres > 1" }, ct);

var page = await fs.QueryAsync("maui-parcels", 1, new FeatureServerQueryParams
{
    Where = "taxacres > 1",
    OutFields = "objectid,tmk_txt,taxacres",
    ReturnGeometry = false,
    ResultRecordCount = 10,
}, ct);

var stats = await fs.QueryStatisticsAsync("maui-parcels", 1, new FeatureServerStatisticsParams
{
    Where = "taxacres > 0",
    OutStatistics = """[{"statisticType":"sum","onStatisticField":"taxacres","outStatisticFieldName":"total_acres"}]""",
    GroupByFieldsForStatistics = "zone_code",
}, ct);

Console.WriteLine($"{layer.Name}: total={total}, rows={page.Features?.Count}, stats={stats.Features?.Count}");
```

To read all pages safely without silently looping on repeated offsets, stream
with `await foreach (var p in fs.QueryPagesAsync("maui-parcels", 1, query, ct))`.

## OGC API Features

```csharp
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;

using var http = new HttpClient { BaseAddress = new Uri("https://demo.honua.io/") };
var ogc = new HonuaOgcFeaturesClient(http);

var collections = await ogc.ListCollectionsAsync(ct);
var items = await ogc.GetItemsAsync("maui-parcels", new OgcItemsParams
{
    Filter = "taxacres > 1",
    Limit = 5,
    Bbox = [-156.5, 20.7, -156.3, 20.9],
}, ct);

Console.WriteLine($"collections={collections.Count}, returned={items.Features?.Count ?? 0}");
```

## Common traps

- **Attributes are `JsonElement`, not `object`.** Read values with
  `GetString()`, `GetDouble()`, or `TryGetInt64(out _)` for AOT safety.
- **OGC uses CQL2 `Filter`, FeatureServer uses SQL `Where`.** Do not pass SQL
  predicates to `OgcItemsParams.Filter`.
- **Keep `HttpClient.BaseAddress` trailing-slash consistent** and reuse a
  single `HttpClient` or register clients via `AddHonua()` / DI in production.
- **Set `MaxPages` when paging** if you need a strict upper bound on requests.
