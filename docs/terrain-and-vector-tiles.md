---
type: guide
title: "Consume Terrain-RGB, Quantized-Mesh, and VectorTileServer"
description: "Fetch elevation tiles and decode heights with IHonuaTerrainClient and TerrainElevationDecoder, and read styles, sprites, glyphs, tilemaps, and MVT tiles with IHonuaVectorTileServerClient."
tags: [terrain, elevation, vector-tiles, geoservices, coverages]
---
# Terrain Elevation and VectorTileServer

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes.

The SDK provides dedicated, NativeAOT-safe typed clients for elevation tiles and vector tile
services:

- `Honua.Sdk.Coverages`: `IHonuaTerrainClient` (`HonuaTerrainClient`) and `TerrainElevationDecoder`
  for Terrain-RGB PNG tiles and `quantized-mesh-1.0` binary terrain tiles.
- `Honua.Sdk.GeoServices`: `IHonuaVectorTileServerClient` (`HonuaVectorTileServerClient`) for
  GeoServices `VectorTileServer` metadata, styles, sprites, font glyphs, tile availability maps,
  and protobuf vector tiles (MVT).

## Install and Register

```bash
dotnet add package Honua.Sdk.Coverages
dotnet add package Honua.Sdk.GeoServices
```

```csharp
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.GeoServices.Extensions;

builder.Services.AddHonuaTerrain(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.ApiKey = apiKey;
});

builder.Services.AddHonuaVectorTileServer(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.BearerTokenProvider = ct => tokenProvider.GetAccessTokenAsync(ct);
});
```

## Terrain-RGB and Quantized-Mesh (`IHonuaTerrainClient`)

`IHonuaTerrainClient` covers both raster elevation (`tile.json` + `{z}/{x}/{y}.png`) and
triangulated 3D terrain (`layer.json` + `{z}/{x}/{y}.terrain`).

```csharp
using Honua.Sdk.Coverages.Terrain;

// Terrain-RGB metadata and tile fetch
var rgbMeta = await terrainClient.GetTerrainRgbMetadataAsync("alps-dem", cancellationToken);
var rgbTile = await terrainClient.GetTerrainRgbTileAsync(
    "alps-dem",
    new TerrainTileRequest(Z: 8, X: 134, Y: 90),
    cancellationToken);

// Quantized-Mesh metadata, optional octvertexnormals negotiation, and 88-byte header parse
var qmMeta = await terrainClient.GetQuantizedMeshMetadataAsync("alps-dem", cancellationToken);
var qmTile = await terrainClient.GetQuantizedMeshTileAsync(
    "alps-dem",
    new QuantizedMeshTileRequest { Z = 4, X = 10, Y = 5, IncludeOctVertexNormals = true },
    cancellationToken);
var qmHeader = await terrainClient.GetQuantizedMeshHeaderAsync(
    "alps-dem",
    new QuantizedMeshTileRequest { Z = 4, X = 10, Y = 5 },
    cancellationToken);

Console.WriteLine($"Elevation range: {qmHeader.MinimumHeight:F1}m to {qmHeader.MaximumHeight:F1}m");
```

### Decoding Elevation Values (`TerrainElevationDecoder`)

`TerrainElevationDecoder` provides allocation-free helpers for Terrain-RGB pixels and raw or
gzip-compressed Quantized-Mesh headers:

```csharp
var (r, g, b) = TerrainElevationDecoder.EncodeTerrainRgbElevation(4808.7);
var meters = TerrainElevationDecoder.DecodeTerrainRgbElevation(r, g, b);
var isNoData = TerrainElevationDecoder.IsTerrainRgbNoData(0, 0, 0); // true (-10000.0 m sentinel)

var header = TerrainElevationDecoder.ReadQuantizedMeshHeader(qmTile.Bytes.Span);
```

HTTP failures throw `HonuaCoveragesException` with HTTP status and Problem Details text.

## VectorTileServer (`IHonuaVectorTileServerClient`)

`IHonuaVectorTileServerClient` targets `/rest/services/{serviceId}/VectorTileServer` and exposes
service metadata, root and nested style JSON, sprites, font glyph PBFs, tilemaps, and `.pbf` vector
tiles.

```csharp
using Honua.Sdk.GeoServices.VectorTileServer;

var metadata = await vectorTileClient.GetServiceMetadataAsync("basemap", cancellationToken);
var styleJson = await vectorTileClient.GetRootStyleJsonAsync("basemap", cancellationToken);
var spritePng = await vectorTileClient.GetSpriteResourceAsync("basemap", "sprite@2x.png", cancellationToken);
var glyphs = await vectorTileClient.GetFontGlyphsAsync(
    "basemap",
    new VectorTileFontRangeRequest { FontStack = "DejaVu Sans", Range = "0-255" },
    cancellationToken);

var tileMap = await vectorTileClient.GetTileMapAsync(
    "basemap",
    new VectorTileMapRequest { Z = 4, Y = 3, X = 2, Width = 4, Height = 2 },
    cancellationToken);

var tile = await vectorTileClient.GetTileAsync(
    "basemap",
    new VectorTileCoordinates(Z: 5, Y: 11, X: 9),
    cancellationToken);

if (!tile.IsEmpty)
{
    Console.WriteLine($"Fetched {tile.Bytes.Length} bytes (ETag={tile.ETag})");
}
```

Empty tiles (`204 No Content`) return `tile.IsEmpty == true` without throwing. GeoServices error
envelopes (including HTTP 200 error payloads) throw `HonuaFeatureServerException`.

## Runnable Sample

Run the self-contained console walkthrough covering Terrain-RGB, Quantized-Mesh, and
VectorTileServer in
[examples/Wave25GeospatialShowcase](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/Wave25GeospatialShowcase):

```bash
dotnet run --project examples/Wave25GeospatialShowcase/Wave25GeospatialShowcase.csproj
```
