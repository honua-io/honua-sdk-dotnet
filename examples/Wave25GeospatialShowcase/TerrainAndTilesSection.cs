// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.GeoServices.VectorTileServer;

namespace Wave25GeospatialShowcase;

internal static class TerrainAndTilesSection
{
    public static async Task<(float MaxHeightMeters, int VectorTileBytes)> RunAsync(
        TextWriter output,
        CancellationToken cancellationToken)
    {
        var maxHeight = await RunTerrainAsync(output, cancellationToken);
        var tileBytes = await RunVectorTileServerAsync(output, cancellationToken);
        return (maxHeight, tileBytes);
    }

    private static async Task<float> RunTerrainAsync(TextWriter output, CancellationToken cancellationToken)
    {
        var qmGzip = InProcessMockHandler.GzipCompress(BuildQuantizedMeshHeader(-12.5f, 4205.25f));
        using var http = InProcessMockHandler.CreateClient(req => RouteTerrainRequest(req, qmGzip));
        IHonuaTerrainClient client = new HonuaTerrainClient(http);

        var rgbMeta = await client.GetTerrainRgbMetadataAsync("alps-dem", cancellationToken);
        var rgbTile = await client.GetTerrainRgbTileAsync("alps-dem", new TerrainTileRequest(Z: 8, X: 134, Y: 90), cancellationToken);
        var (r, g, b) = TerrainElevationDecoder.EncodeTerrainRgbElevation(4808.7);
        var decodedMeters = TerrainElevationDecoder.DecodeTerrainRgbElevation(r, g, b);

        var qmMeta = await client.GetQuantizedMeshMetadataAsync("alps-dem", cancellationToken);
        var qmHeader = await client.GetQuantizedMeshHeaderAsync(
            "alps-dem",
            new QuantizedMeshTileRequest { Z = 4, X = 10, Y = 5, IncludeOctVertexNormals = true },
            cancellationToken);

        await output.WriteLineAsync(
            $"[Terrain] RGB tileSize={rgbMeta.Encoding.TileSize} bytes={rgbTile.Bytes.Length} decoded={decodedMeters:F1}m | QM format={qmMeta.Format} range={qmHeader.MinimumHeight:F1}..{qmHeader.MaximumHeight:F1}m",
            cancellationToken);

        return qmHeader.MaximumHeight;
    }

    private static async Task<int> RunVectorTileServerAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var http = InProcessMockHandler.CreateClient(RouteVectorTileRequest);
        IHonuaVectorTileServerClient client = new HonuaVectorTileServerClient(http);

        var metadata = await client.GetServiceMetadataAsync("basemap", cancellationToken);
        var styleJson = await client.GetRootStyleJsonAsync("basemap", cancellationToken);
        var tileMap = await client.GetTileMapAsync(
            "basemap",
            new VectorTileMapRequest { Z = 4, Y = 3, X = 2, Width = 2, Height = 2 },
            cancellationToken);
        var tile = await client.GetTileAsync("basemap", new VectorTileCoordinates(Z: 5, Y: 11, X: 9), cancellationToken);

        await output.WriteLineAsync(
            $"[VectorTileServer] name={metadata.Name} styleChars={styleJson.Length} tileMapCells={tileMap.Data.Count} tileBytes={tile.Bytes.Length}",
            cancellationToken);

        return tile.Bytes.Length;
    }

    private static HttpResponseMessage RouteTerrainRequest(HttpRequestMessage request, byte[] qmGzip)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/tile.json", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""
                {"tilejson":"3.0.0","name":"alps-dem","scheme":"xyz","tiles":["https://honua.example/terrain/alps-dem/{z}/{x}/{y}.png"],"minzoom":0,"maxzoom":14,"bounds":[5.5,45.0,10.5,48.0],"format":"terrain-rgb","encoding":{"type":"terrain-rgb","units":"meters","tileSize":256},"source":{"datasetId":"alps-dem","layerId":7,"rasterIds":[101],"rasterCount":1,"sourceSrid":4326},"noData":{"terrainRgbSentinelMeters":-10000.0,"terrainRgbSentinel":[0,0,0]},"coverage":{"wgs84Bounds":[5.5,45.0,10.5,48.0],"minZoom":0,"maxZoom":14,"rasterCount":1,"hasCoverage":true},"capabilities":{"terrainRgb":{"capability":"raster.terrain-rgb","format":"terrain-rgb","available":true,"status":"available"},"quantizedMesh":{"capability":"serve.terrain-quantized-mesh","format":"quantized-mesh-1.0","available":true,"status":"available"}},"links":[],"supported":true}
                """);
        }

        if (path.EndsWith("/layer.json", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""
                {"tilejson":"2.1.0","name":"alps-dem","version":"1.1.0","format":"quantized-mesh-1.0","scheme":"tms","projection":"EPSG:4326","minzoom":0,"maxzoom":14,"tiles":["https://honua.example/terrain/alps-dem/{z}/{x}/{y}.terrain"],"extensions":["octvertexnormals"],"available":[[{"startX":0,"startY":0,"endX":1,"endY":0}]],"coverage":{"minZoom":0,"maxZoom":14,"rasterCount":1,"hasCoverage":true},"capabilities":{"terrainRgb":{"capability":"raster.terrain-rgb","format":"terrain-rgb","available":true,"status":"available"},"quantizedMesh":{"capability":"serve.terrain-quantized-mesh","format":"quantized-mesh-1.0","available":true,"status":"available"}},"links":[],"source":{"datasetId":"alps-dem","layerId":7,"rasterIds":[101],"rasterCount":1},"supported":true}
                """);
        }

        if (path.EndsWith(".terrain", StringComparison.Ordinal))
        {
            var resp = InProcessMockHandler.Binary(qmGzip, "application/vnd.quantized-mesh");
            resp.Content.Headers.ContentEncoding.Add("gzip");
            return resp;
        }

        return InProcessMockHandler.Binary([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "image/png");
    }

    private static HttpResponseMessage RouteVectorTileRequest(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/VectorTileServer", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"name":"basemap","capabilities":"TilesOnly","type":"indexedVector","tiles":["tile/{z}/{y}/{x}.pbf"],"minLOD":0,"maxLOD":14,"tileInfo":{"rows":512,"cols":512,"dpi":96,"format":"pbf","spatialReference":{"wkid":102100,"latestWkid":3857}}}""");
        }

        if (path.EndsWith("/resources/styles/root.json", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"version":8,"sources":{"basemap":{"type":"vector"}},"layers":[]}""");
        }

        if (path.Contains("/tilemap", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"adjusted":false,"location":{"left":2,"top":3,"width":2,"height":2},"data":[1,1,1,0]}""");
        }

        return InProcessMockHandler.Binary([0x1A, 0x05, 0x01, 0x02, 0x03], "application/x-protobuf");
    }

    private static byte[] BuildQuantizedMeshHeader(float minHeight, float maxHeight)
    {
        var bytes = new byte[TerrainElevationDecoder.QuantizedMeshHeaderSize];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(0, 8), 1000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8, 8), 2000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16, 8), 3000.0);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(24, 4), minHeight);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(28, 4), maxHeight);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(56, 8), 6378137.0);
        return bytes;
    }
}
