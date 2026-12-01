// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.Coverages.Terrain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class HonuaTerrainClientTests
{
    private const string TileJson = """
        {"tilejson":"3.0.0","name":"alps-dem","scheme":"xyz","tiles":["https://honua.example/terrain/alps-dem/{z}/{x}/{y}.png"],"minzoom":0,"maxzoom":14,"bounds":[5.5,45.0,10.5,48.0],"format":"terrain-rgb","encoding":{"type":"mapbox-terrain-rgb","formula":"elevationMeters = -10000 + ((R * 256 * 256 + G * 256 + B) * 0.1)","units":"meters","tileSize":256},"source":{"datasetId":"alps-dem","layerId":7,"rasterIds":[101],"rasterCount":1,"sourceSrid":4326},"noData":{"terrainRgbSentinelMeters":-10000.0,"terrainRgbSentinel":[0,0,0]},"coverage":{"wgs84Bounds":[5.5,45.0,10.5,48.0],"minZoom":0,"maxZoom":14,"rasterCount":1,"hasCoverage":true},"capabilities":{"terrainRgb":{"capability":"raster.terrain-rgb","format":"terrain-rgb","available":true,"status":"available"},"quantizedMesh":{"capability":"serve.terrain-quantized-mesh","format":"quantized-mesh-1.0","available":true,"status":"available"}},"links":[{"rel":"self","href":"/terrain/alps-dem/tile.json","type":"application/json","format":"terrain-rgb","title":"Terrain-RGB"}],"supported":true}
        """;

    private const string LayerJson = """
        {"tilejson":"2.1.0","name":"alps-dem","version":"1.1.0","format":"quantized-mesh-1.0","scheme":"tms","projection":"EPSG:4326","minzoom":0,"maxzoom":14,"tiles":["https://honua.example/terrain/alps-dem/{z}/{x}/{y}.terrain"],"extensions":["octvertexnormals"],"available":[[{"startX":0,"startY":0,"endX":1,"endY":0}]],"coverage":{"minZoom":0,"maxZoom":14,"rasterCount":1,"hasCoverage":true},"capabilities":{"terrainRgb":{"capability":"raster.terrain-rgb","format":"terrain-rgb","available":true,"status":"available"},"quantizedMesh":{"capability":"serve.terrain-quantized-mesh","format":"quantized-mesh-1.0","available":true,"status":"available"}},"links":[],"source":{"datasetId":"alps-dem","layerId":7,"rasterIds":[101],"rasterCount":1},"supported":true}
        """;

    [Fact]
    public async Task TerrainRgbEndpoints_UseExactServerRoutes()
    {
        var pngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        var handler = new RecordingHttpMessageHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/tile.json", StringComparison.Ordinal)
                ? RecordingHttpMessageHandler.JsonResponse(TileJson)
                : RecordingHttpMessageHandler.BinaryResponse(pngBytes, "image/png"));

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaTerrainClient(http);

        var metadata = await client.GetTerrainRgbMetadataAsync("alps-dem");
        var tile = await client.GetTerrainRgbTileAsync("alps-dem", new TerrainTileRequest(Z: 8, X: 134, Y: 90));

        Assert.Equal("3.0.0", metadata.TileJson);
        Assert.Equal(256, metadata.Encoding.TileSize);
        Assert.True(metadata.Capabilities.QuantizedMesh.Available);
        Assert.Equal(pngBytes, tile.Bytes.ToArray());
        Assert.Equal("/terrain/alps-dem/tile.json", handler.Requests[0].RequestUri!.PathAndQuery);
        Assert.Equal("/terrain/alps-dem/8/134/90.png", handler.Requests[1].RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task QuantizedMeshEndpoints_SendNormalsNegotiationAndParseGzipHeader()
    {
        var gzippedQm = Gzip(BuildQuantizedMeshHeaderBytes(minHeight: -12.5f, maxHeight: 4205.25f));
        var handler = new RecordingHttpMessageHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/layer.json", StringComparison.Ordinal))
            {
                return RecordingHttpMessageHandler.JsonResponse(LayerJson);
            }

            var resp = RecordingHttpMessageHandler.BinaryResponse(gzippedQm, "application/vnd.quantized-mesh");
            resp.Content.Headers.ContentEncoding.Add("gzip");
            return resp;
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaTerrainClient(http);

        var metadata = await client.GetQuantizedMeshMetadataAsync("alps-dem");
        var tile = await client.GetQuantizedMeshTileAsync("alps-dem", new QuantizedMeshTileRequest { Z = 4, X = 10, Y = 5, IncludeOctVertexNormals = true });
        var header = await client.GetQuantizedMeshHeaderAsync("alps-dem", new QuantizedMeshTileRequest { Z = 4, X = 10, Y = 5 });

        Assert.Equal("quantized-mesh-1.0", metadata.Format);
        Assert.Equal("octvertexnormals", Assert.Single(metadata.Extensions));
        Assert.True(tile.IsGzipEncoded);
        Assert.Equal(-12.5f, header.MinimumHeight);
        Assert.Equal(4205.25f, header.MaximumHeight);
        Assert.Equal("/terrain/alps-dem/layer.json", handler.Requests[0].RequestUri!.PathAndQuery);
        Assert.Equal("/terrain/alps-dem/4/10/5.terrain?extensions=octvertexnormals", handler.Requests[1].RequestUri!.PathAndQuery);
        Assert.Contains("octvertexnormals", handler.Requests[1].Headers.Accept.ToString(), StringComparison.Ordinal);
        Assert.Equal("/terrain/alps-dem/4/10/5.terrain", handler.Requests[2].RequestUri!.PathAndQuery);
    }

    [Fact]
    public void TerrainElevationDecoder_RoundTripsTerrainRgbAndQuantizedMeshHeader()
    {
        Assert.True(TerrainElevationDecoder.IsTerrainRgbNoData(0, 0, 0));
        Assert.Equal(-10000.0, TerrainElevationDecoder.DecodeTerrainRgbElevation(0, 0, 0));

        var (r, g, b) = TerrainElevationDecoder.EncodeTerrainRgbElevation(8848.9);
        Assert.False(TerrainElevationDecoder.IsTerrainRgbNoData(r, g, b));
        Assert.Equal(8848.9, TerrainElevationDecoder.DecodeTerrainRgbElevation(r, g, b), precision: 1);

        var parsed = TerrainElevationDecoder.ReadQuantizedMeshHeader(BuildQuantizedMeshHeaderBytes(minHeight: 100f, maxHeight: 2500f));
        Assert.Equal(100f, parsed.MinimumHeight);
        Assert.Equal(2500f, parsed.MaximumHeight);
    }

    [Fact]
    public async Task GetTerrainRgbMetadataAsync_SurfacesProblemDetailsOnFailure()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            RecordingHttpMessageHandler.JsonResponse("""{"title":"Not Found","detail":"Dataset missing"}""", HttpStatusCode.NotFound));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaTerrainClient(http);

        var ex = await Assert.ThrowsAsync<HonuaCoveragesException>(() => client.GetTerrainRgbMetadataAsync("missing"));
        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
        Assert.Contains("Dataset missing", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddHonuaTerrain_ValidatesOptionsAndResolvesClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaTerrain(o =>
        {
            o.BaseAddress = new Uri("https://honua.example");
            o.ApiKey = "secret";
        });
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaTerrainClient>(provider.GetRequiredService<IHonuaTerrainClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaTerrain(o => o.BaseAddress = null));
    }

    private static byte[] BuildQuantizedMeshHeaderBytes(float minHeight, float maxHeight)
    {
        var bytes = new byte[TerrainElevationDecoder.QuantizedMeshHeaderSize];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(0, 8), 1000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8, 8), 2000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16, 8), 3000.0);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(24, 4), minHeight);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(28, 4), maxHeight);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(32, 8), 1000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(40, 8), 2000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(48, 8), 3000.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(56, 8), 6378137.0);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(64, 8), 0.1);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(72, 8), 0.2);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(80, 8), 0.3);
        return bytes;
    }

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }
}
