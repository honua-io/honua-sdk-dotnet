// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Tests.Fixtures;
using Honua.Sdk.GeoServices.VectorTileServer;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.GeoServices.Tests.VectorTileServer;

public sealed class HonuaVectorTileServerClientTests
{
    private const string ServiceMetadataJson = """
        {"name":"basemap","capabilities":"TilesOnly","type":"indexedVector","tiles":["tile/{z}/{y}/{x}.pbf"],"exportTilesAllowed":false,"minLOD":0,"maxLOD":14,"defaultStyles":"resources/styles","tileMap":"tilemap","tileInfo":{"rows":512,"cols":512,"dpi":96,"format":"pbf","origin":{"x":-20037508.34,"y":20037508.34},"spatialReference":{"wkid":102100,"latestWkid":3857},"lods":[{"level":0,"resolution":78271.516,"scale":295828763.79}]}}
        """;

    private const string RootStyleJson = """{"version":8,"sources":{"esri":{"type":"vector"}},"layers":[]}""";
    private const string TileMapJson = """{"adjusted":false,"location":{"left":2,"top":3,"width":4,"height":2},"data":[1,1,1,1,1,1,0,0]}""";

    [Fact]
    public async Task MetadataStylesAndAssets_MatchExactServerRoutes()
    {
        var seen = new List<string>();
        var spriteBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        var fontBytes = new byte[] { 0x1A, 0x05, 0x01, 0x02, 0x03 };

        var client = CreateClient(request =>
        {
            seen.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(RouteResourceResponse(request.RequestUri.AbsolutePath, spriteBytes, fontBytes));
        });

        var metadata = await client.GetServiceMetadataAsync("basemap");
        var styleJson = await client.GetRootStyleJsonAsync("basemap");
        var spritePng = await client.GetSpriteResourceAsync("basemap", "sprite@2x.png");
        var spriteJson = await client.GetSpriteResourceAsync("basemap", "sprite.json");
        var glyphs = await client.GetFontGlyphsAsync("basemap", new VectorTileFontRangeRequest { FontStack = "DejaVu Sans", Range = "0-255" });

        Assert.Equal("basemap", metadata.Name);
        Assert.Equal(3857, metadata.TileInfo!.SpatialReference!.LatestWkid);
        Assert.Contains("\"version\":8", styleJson, StringComparison.Ordinal);
        Assert.Equal(spriteBytes, spritePng.Bytes.ToArray());
        Assert.Equal("{}", Encoding.UTF8.GetString(spriteJson.Bytes.Span));
        Assert.Equal(fontBytes, glyphs.Bytes.ToArray());
        Assert.Equal(
            [
                "/rest/services/basemap/VectorTileServer?f=json",
                "/rest/services/basemap/VectorTileServer/resources/styles/root.json",
                "/rest/services/basemap/VectorTileServer/resources/sprites/sprite%402x.png",
                "/rest/services/basemap/VectorTileServer/resources/sprites/sprite.json",
                "/rest/services/basemap/VectorTileServer/resources/fonts/DejaVu%20Sans/0-255.pbf",
            ],
            seen);
    }

    [Fact]
    public async Task TileMapAndTiles_ParseAvailabilityAndHandleEmpty204Tiles()
    {
        var seen = new List<string>();
        var pbfBytes = new byte[] { 0x1A, 0x05, 0x01, 0x02, 0x03 };

        var client = CreateClient(request =>
        {
            seen.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(RouteTileResponse(request.RequestUri.AbsolutePath, pbfBytes));
        });

        var rootTileMap = await client.GetRootTileMapAsync("basemap");
        var blockTileMap = await client.GetTileMapAsync("basemap", new VectorTileMapRequest { Z = 4, Y = 3, X = 2, Width = 4, Height = 2 });
        var tile = await client.GetTileAsync("basemap", new VectorTileCoordinates(Z: 5, Y: 11, X: 9));
        var emptyTile = await client.GetTileAsync("basemap", new VectorTileCoordinates(Z: 5, Y: 0, X: 0));

        Assert.Equal(8, rootTileMap.Data.Count);
        Assert.Equal(4, blockTileMap.Location.Width);
        Assert.Equal(2, blockTileMap.Location.Height);
        Assert.Equal(pbfBytes, tile.Bytes.ToArray());
        Assert.Equal("\"vts-etag\"", tile.ETag);
        Assert.True(emptyTile.IsEmpty);
        Assert.Equal(
            [
                "/rest/services/basemap/VectorTileServer/tilemap",
                "/rest/services/basemap/VectorTileServer/tilemap/4/3/2/4/2",
                "/rest/services/basemap/VectorTileServer/tile/5/11/9.pbf",
                "/rest/services/basemap/VectorTileServer/tile/5/0/0.pbf",
            ],
            seen);
    }

    [Fact]
    public async Task GetTileAsync_SignInPageInsteadOfTheTile_IsRaised()
    {
        const string page = "<html><body>Sign in</body></html>";
        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(page, Encoding.UTF8, "text/html"),
        })))
        {
            BaseAddress = new Uri("https://gis.example.com/"),
        };

        var failure = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            new HonuaVectorTileServerClient(http).GetTileAsync("basemap", new VectorTileCoordinates(1, 0, 0)));

        Assert.Equal(page, failure.ResponseBody);
    }

    [Fact]
    public async Task Http200GeoServicesErrorEnvelopeAndBasePathPrefix_AreHandledProperly()
    {
        Uri? captured = null;
        var http = new HttpClient(new MockHttpHandler(request =>
        {
            captured = request.RequestUri;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"error":{"code":498,"message":"Invalid token"}}"""));
        }))
        {
            BaseAddress = new Uri("https://gis.example.com/gis/"),
        };

        var client = new HonuaVectorTileServerClient(http);
        var tileError = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.GetTileAsync("basemap", new VectorTileCoordinates(1, 0, 0)));
        var spriteError = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.GetSpriteResourceAsync("basemap", "sprite.json"));

        Assert.Equal(498, tileError.GeoServicesErrorCode);
        Assert.Equal(498, spriteError.GeoServicesErrorCode);
        Assert.Equal("https://gis.example.com/gis/rest/services/basemap/VectorTileServer/resources/sprites/sprite.json", captured?.AbsoluteUri);
    }

    [Fact]
    public void AddHonuaVectorTileServer_ValidatesOptionsAndResolvesClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaVectorTileServer(o =>
        {
            o.BaseAddress = new Uri("https://honua.example.com");
            o.BearerToken = "token";
        });
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaVectorTileServerClient>(provider.GetRequiredService<IHonuaVectorTileServerClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaVectorTileServer(o => o.BaseAddress = null));
    }

    private static HttpResponseMessage RouteResourceResponse(string path, byte[] spriteBytes, byte[] fontBytes)
    {
        if (path.EndsWith("/VectorTileServer", StringComparison.Ordinal))
        {
            return TestHelpers.CreateRawJsonResponse(ServiceMetadataJson);
        }

        if (path.EndsWith("/resources/styles/root.json", StringComparison.Ordinal))
        {
            return TestHelpers.CreateRawJsonResponse(RootStyleJson);
        }

        if (path.EndsWith("/resources/sprites/sprite.json", StringComparison.Ordinal))
        {
            return TestHelpers.CreateRawJsonResponse("{}");
        }

        if (path.Contains("/resources/sprites/", StringComparison.Ordinal))
        {
            return BinaryResponse(spriteBytes, "image/png");
        }

        return BinaryResponse(fontBytes, "application/x-protobuf");
    }

    private static HttpResponseMessage RouteTileResponse(string path, byte[] pbfBytes)
    {
        if (path.Contains("/tilemap", StringComparison.Ordinal))
        {
            return TestHelpers.CreateRawJsonResponse(TileMapJson);
        }

        if (path.EndsWith("/tile/5/11/9.pbf", StringComparison.Ordinal))
        {
            var response = BinaryResponse(pbfBytes, "application/vnd.mapbox-vector-tile");
            response.Headers.ETag = new EntityTagHeaderValue("\"vts-etag\"");
            return response;
        }

        return new HttpResponseMessage(HttpStatusCode.NoContent);
    }

    private static HttpResponseMessage BinaryResponse(byte[] bytes, string mediaType)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return response;
    }

    private static HonuaVectorTileServerClient CreateClient(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        => new(new HttpClient(new MockHttpHandler(handler)) { BaseAddress = new Uri("http://localhost:5000") });
}
