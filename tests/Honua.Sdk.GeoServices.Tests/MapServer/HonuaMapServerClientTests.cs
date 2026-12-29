// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.Geometry.Vector;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.GeoServices.Tests.MapServer;

public sealed class HonuaMapServerClientTests
{
    [Fact]
    public async Task MapServer_ServiceInfoExportAndTile_MatchServerWireContract()
    {
        var requests = new List<(string PathAndQuery, string? Body)>();
        using var handler = CreateMapServerHandler(requests);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMapServerClient(http);

        var info = await client.GetServiceInfoAsync("parcels");
        Assert.Equal("Parcels", info.MapName);
        Assert.Single(info.Layers);

        var exported = await client.ExportMapAsync("parcels", new MapServerExportRequest
        {
            BoundingBox = "-122.5,37.7,-122.3,37.8",
            Width = 256,
            Height = 256,
        });
        Assert.Equal("image/png", exported.ContentType);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], exported.ImageBytes);

        var tile = await client.GetTileAsync("parcels", new MapServerTileRequest { Z = 2, Y = 1, X = 3 });
        Assert.Equal([1, 2, 3], tile.Data);
        Assert.Contains(requests, r => r.PathAndQuery == "/rest/services/parcels/MapServer?f=json");
        Assert.Contains(requests, r => r.PathAndQuery == "/rest/services/parcels/MapServer/export" && r.Body!.Contains("size=256%2C256", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MapServer_IdentifyFindAndLegend_MatchServerWireContract()
    {
        var requests = new List<(string PathAndQuery, string? Body)>();
        using var handler = CreateMapServerHandler(requests);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMapServerClient(http);

        var identified = await client.IdentifyAsync("parcels", new MapServerIdentifyRequest
        {
            Geometry = "-122.4,37.75",
            MapExtent = "-122.5,37.7,-122.3,37.8",
            ImageDisplay = "256,256,96",
        });
        Assert.Single(identified.Results);
        Assert.Equal("P-1", identified.Results[0].Value);

        var found = await client.FindAsync("parcels", new MapServerFindRequest
        {
            SearchText = "Alice",
            LayerIds = [0],
            SearchFields = ["OWNER"],
        });
        Assert.Single(found.Results);
        Assert.Equal("OWNER", found.Results[0].FoundFieldName);

        var legend = await client.GetLegendAsync("parcels", new MapServerLegendRequest { Size = 24 });
        Assert.Single(legend.Layers);
        Assert.Equal("Residential", legend.Layers[0].Legend[0].Label);
        Assert.Contains(requests, r => r.PathAndQuery == "/rest/services/parcels/MapServer/legend?f=json&size=24");
    }

    [Fact]
    public void FeatureServerVectorFormats_MapsFlatGeobufAndGeoParquet()
    {
        Assert.Equal(VectorPayloadFormat.FlatGeobuf, FeatureServerVectorFormats.FromFeatureServerFormat(FeatureServerFormat.FlatGeobuf));
        Assert.Equal(VectorPayloadFormat.GeoParquet, FeatureServerVectorFormats.FromFeatureServerFormat(FeatureServerFormat.Parquet));
        Assert.Equal(FeatureServerFormat.FlatGeobuf, FeatureServerVectorFormats.ToFeatureServerFormat(VectorPayloadFormat.FlatGeobuf));
        Assert.Equal(FeatureServerFormat.Parquet, FeatureServerVectorFormats.ToFeatureServerFormat(VectorPayloadFormat.GeoParquet));
    }

    [Fact]
    public void AddHonuaMapServer_ResolvesClientAndValidatesOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaMapServer(o => o.BaseAddress = new Uri("https://honua.test"));

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaMapServerClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaMapServer(_ => { }));
    }

    [Fact]
    public async Task GetTileAsync_ThrowsFeatureServerException_OnUnexpectedJson200WithoutErrorEnvelope()
    {
        const string payload = """{"status":"empty"}""";
        using var handler = new DelegateHandler(_ => Task.FromResult(JsonResponse(payload)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMapServerClient(http);

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.GetTileAsync("Parcels", new MapServerTileRequest { Z = 2, Y = 1, X = 3 }));

        Assert.Contains("application/json", ex.Message, StringComparison.Ordinal);
        Assert.Equal(payload, ex.ResponseBody);
    }

    [Fact]
    public async Task ExportAndTile_SignInPageInsteadOfTheImage_IsRaised()
    {
        const string page = "<html><body>Sign in</body></html>";
        using var handler = new DelegateHandler(_ => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page, Encoding.UTF8, "text/html") }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMapServerClient(http);

        var tile = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.GetTileAsync("Parcels", new MapServerTileRequest { Z = 2, Y = 1, X = 3 }));
        var export = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.ExportMapAsync("Parcels", new MapServerExportRequest { BoundingBox = "0,0,1,1" }));

        Assert.Equal((page, page), (tile.ResponseBody, export.ResponseBody));
    }

    [Fact]
    public async Task ServiceInAFolder_KeepsItsSlash_AndDotSegmentsAreRefused()
    {
        var requests = new List<(string PathAndQuery, string? Body)>();
        using var handler = CreateMapServerHandler(requests);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMapServerClient(http);

        await client.GetTileAsync("Public Works/Parcels", new MapServerTileRequest { Z = 2, Y = 1, X = 3 });

        Assert.StartsWith("/rest/services/Public%20Works/Parcels/MapServer/", Assert.Single(requests).PathAndQuery, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetTileAsync("..", new MapServerTileRequest { Z = 0, Y = 0, X = 0 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetTileAsync("a/../b", new MapServerTileRequest { Z = 0, Y = 0, X = 0 }));
    }

    private static DelegateHandler CreateMapServerHandler(List<(string PathAndQuery, string? Body)> requests) => new(async req =>
    {
        var body = req.Content is null ? null : await req.Content.ReadAsStringAsync();
        requests.Add((req.RequestUri!.PathAndQuery, body));
        return RouteMapServerResponse(req.RequestUri.AbsolutePath);
    });

    private static HttpResponseMessage RouteMapServerResponse(string path)
    {
        if (path.EndsWith("/MapServer", StringComparison.Ordinal))
        {
            return JsonResponse("""{"mapName":"Parcels","units":"esriMeters","layers":[{"id":0,"name":"Parcels","defaultVisibility":true}]}""");
        }

        if (path.EndsWith("/MapServer/export", StringComparison.Ordinal))
        {
            return PngResponse([0x89, 0x50, 0x4E, 0x47]);
        }

        if (path.EndsWith("/MapServer/identify", StringComparison.Ordinal))
        {
            return JsonResponse("""{"results":[{"layerId":0,"layerName":"Parcels","value":"P-1","attributes":{"APN":"123"}}]}""");
        }

        if (path.EndsWith("/MapServer/find", StringComparison.Ordinal))
        {
            return JsonResponse("""{"results":[{"layerId":0,"layerName":"Parcels","foundFieldName":"OWNER","value":"Alice"}]}""");
        }

        if (path.EndsWith("/MapServer/legend", StringComparison.Ordinal))
        {
            return JsonResponse("""{"layers":[{"layerId":0,"layerName":"Parcels","legend":[{"label":"Residential","contentType":"image/png","width":20,"height":20}]}]}""");
        }

        return path.EndsWith("/MapServer/tile/2/1/3", StringComparison.Ordinal)
            ? PngResponse([1, 2, 3])
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage PngResponse(byte[] bytes)
    {
        var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        resp.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return resp;
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private sealed class DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request);
    }
}
