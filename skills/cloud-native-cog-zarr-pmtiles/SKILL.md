---
name: cloud-native-cog-zarr-pmtiles
description: Read Cloud-Optimized GeoTIFFs (COG), Zarr arrays, and PMTiles archives over HTTP byte-range requests with bounded transfer budgets using Honua.Sdk.Cog.
---

# Cloud-Native COG, Zarr, and PMTiles Reads

Target: `Honua.Sdk.Cog` (`7.0.0`, `net11.0`). Enable `o.UseZarr = true` and `o.UsePmTiles = true` in `AddHonua` (only `UseCog` defaults to `true`).

## 1. Open a bounded `HonuaCogSession` and read a raster window

Reuse one `HonuaCogSession` per COG so IFD headers are fetched once, compatibility is checked up front, and `HonuaCogTransferLimits` bounds total HTTP range bytes.

```csharp
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Models;

public static class CogRangeWorkflow
{
    public static async Task<(CogWindowData Window, CogTransferLedger Ledger)> ReadWindowAsync(
        Uri cogUri, CogBounds bounds, HttpClient? httpClient, CancellationToken ct)
    {
        var options = new HonuaCogSessionOptions
        {
            HttpClient = httpClient,
            Limits = new HonuaCogTransferLimits
            {
                MaxWindowBytes = 8L * 1024 * 1024,
                MaxTotalBytes = 16L * 1024 * 1024,
                MaxWindowPixels = 4_194_304,
            },
        };

        await using var session = HonuaCogSession.Open(cogUri, options);
        var support = await session.CheckSupportAsync(CogTileOutputFormat.Png, ct);
        if (!support.IsSupported)
        {
            throw new NotSupportedException($"COG direct read unsupported: {support.Disposition} ({support.Code})");
        }

        var window = await session.ReadWindowAsync(
            new CogWindowRequest { Bounds = bounds, Width = 256, Height = 256 }, ct);
        return (window, session.GetTransferLedger());
    }
}
```

## 2. Inspect Zarr array metadata and decode individual chunks

Fetch `ZarrArrayMetadata` once and pass it into `ZarrChunkRequest.Metadata` to avoid extra `.zarray` / `zarr.json` round-trips per chunk.

```csharp
using Honua.Sdk.Cog.Zarr;

public static class ZarrReadWorkflow
{
    public static async Task<(ZarrArrayMetadata Metadata, byte[]? ChunkData)> ReadFirstChunkAsync(
        IHonuaZarrClient zarr, Uri storeUri, string? arrayPath, CancellationToken ct)
    {
        var metadata = await zarr.GetMetadataAsync(storeUri, arrayPath, ct);
        var coords = Enumerable.Repeat(0, metadata.Shape.Count).ToArray();
        var chunk = await zarr.ReadChunkAsync(storeUri, new ZarrChunkRequest
        {
            ArrayPath = arrayPath,
            ChunkCoordinates = coords,
            Metadata = metadata,
            Decompress = true,
        }, ct);
        return (metadata, chunk?.Data);
    }
}
```

## 3. Read PMTiles headers, metadata, and tiles via range requests

```csharp
using System.Text.Json;
using Honua.Sdk.Cog.PmTiles;

public static class PmTilesReadWorkflow
{
    public static async Task<(PmTilesHeader Header, JsonElement Metadata, byte[]? TileBytes)> ReadCenterTileAsync(
        IHonuaPmTilesClient pmTiles, Uri archiveUri, int x, int y, CancellationToken ct)
    {
        var header = await pmTiles.GetHeaderAsync(archiveUri, ct);
        var metadata = await pmTiles.GetMetadataAsync(archiveUri, ct);
        var tile = await pmTiles.GetTileAsync(archiveUri, new PmTilesTileRequest
        {
            Z = header.CenterZoom,
            X = x,
            Y = y,
            Decompress = true,
        }, ct);
        return (header, metadata, tile?.Data);
    }
}
```

## Common traps

- **Always dispose `HonuaCogSession`** (`await using`) to release pooled HTTP resources when the session owns its `HttpClient`.
- **Check `CheckSupportAsync` first**: unsupported CRS, compression, or untiled GeoTIFFs return `IsSupported == false` with a `CogSupportDisposition` code instead of silently failing mid-tile.
- **Sparse chunks and empty tiles return `null`**: both `HonuaZarrClient.ReadChunkAsync` and `HonuaPmTilesClient.GetTileAsync` return `null` when a chunk or tile is absent.
- **Keep `HonuaCogTransferLimits` tight**: cap `MaxWindowBytes`, `MaxTotalBytes`, and `MaxWindowPixels` before accepting untrusted bounding boxes.
