// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.Edr.Models;

namespace Honua.Sdk.OgcFeatures.Tests.Edr;

public sealed class HonuaEdrClientTests
{
    [Fact]
    public async Task DiscoveryAndCollectionEndpoints_ParseExactServerShapes()
    {
        var seenPaths = new List<string>();
        using var handler = new StubHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            return req.RequestUri.AbsolutePath switch
            {
                "/edr" => Json("""{"title":"Honua EDR","links":[{"href":"/edr/collections","rel":"data"}]}"""),
                "/edr/conformance" => Json("""{"conformsTo":["http://www.opengis.net/spec/ogcapi-edr-1/1.0/conf/core"]}"""),
                "/edr/collections" => Json("""{"collections":[{"id":"temp","title":"Temp","links":[],"crs":["CRS84"],"output_formats":["CoverageJSON"],"parameter_names":{"t2m":{"type":"Parameter","description":{"en":"2m temperature"},"unit":{"label":{"en":"Celsius"},"symbol":"C"},"observedProperty":{"label":{"en":"Air temperature"}}}}}],"links":[]}"""),
                "/edr/collections/temp" => Json("""{"id":"temp","title":"Temp","links":[],"crs":["CRS84"],"output_formats":["CoverageJSON"],"data_queries":{"position":{"link":{"href":"/edr/collections/temp/position","rel":"data"}}},"parameter_names":{}}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEdrClient(http);

        var landing = await client.GetLandingPageAsync();
        var conformance = await client.GetConformanceAsync();
        var collections = await client.GetCollectionsAsync();
        var collection = await client.GetCollectionAsync("temp");

        Assert.Equal("Honua EDR", landing.Title);
        Assert.Single(conformance.ConformsTo);
        Assert.Equal("temp", Assert.Single(collections.Collections).Id);
        Assert.Equal("C", collections.Collections[0].ParameterNames["t2m"].Unit?.Symbol);
        Assert.Equal("Celsius", collections.Collections[0].ParameterNames["t2m"].Unit?.Label?["en"]);
        Assert.Equal("Air temperature", collections.Collections[0].ParameterNames["t2m"].ObservedProperty?.Label?["en"]);
        Assert.Equal("2m temperature", collections.Collections[0].ParameterNames["t2m"].Description?["en"]);
        Assert.Equal("/edr/collections/temp/position", collection.DataQueries?.Position?.Link?.Href);
        Assert.Equal(["/edr", "/edr/conformance", "/edr/collections", "/edr/collections/temp"], seenPaths);
    }

    [Fact]
    public async Task PositionAndCubeQueries_SendExpectedParamsAndHandleNoContent()
    {
        var seenPaths = new List<string>();
        var status = HttpStatusCode.OK;
        using var handler = new StubHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            return status == HttpStatusCode.NoContent
                ? new HttpResponseMessage(HttpStatusCode.NoContent)
                : Json("""{"type":"Coverage","domain":{"type":"Domain","domainType":"PointSeries","axes":{},"referencing":[]},"parameters":{},"ranges":{}}""", "application/prs.coveragejson+json");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEdrClient(http);

        var pos = await client.QueryPositionAsync("temp", new EdrPositionRequest
        {
            Coords = "POINT(-157.8 21.3)",
            DateTime = "2026-01-01T00:00:00Z/2026-01-02T00:00:00Z",
            ParameterNames = ["t2m", "rh"],
            Format = "CoverageJSON",
            Crs = "CRS84",
        });
        var cube = await client.QueryCubeAsync("temp", new EdrCubeRequest
        {
            Bbox = "-158,21,-157,22",
            ResolutionX = 10,
            Crs = "CRS84",
        });
        status = HttpStatusCode.NoContent;
        var empty = await client.QueryPositionAsync("temp", new EdrPositionRequest { Coords = "POINT(0 0)" });

        Assert.Equal("Coverage", pos?.Type);
        Assert.Equal("Coverage", cube?.Type);
        Assert.Null(empty);
        Assert.Contains("/edr/collections/temp/position?", seenPaths[0], StringComparison.Ordinal);
        Assert.Contains("coords=POINT%28-157.8%2021.3%29", seenPaths[0], StringComparison.Ordinal);
        Assert.Contains("parameter-name=t2m%2Crh", seenPaths[0], StringComparison.Ordinal);
        Assert.Contains("/edr/collections/temp/cube?", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("bbox=-158%2C21%2C-157%2C22", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("resolution-x=10", seenPaths[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidCollectionAndBounds_AreRejectedBeforeSending()
    {
        var calls = 0;
        using var handler = new StubHandler(_ => { calls++; return new HttpResponseMessage(HttpStatusCode.OK); });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEdrClient(http);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCollectionAsync("../secret"));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCollectionAsync("a/b"));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.QueryCubeAsync("temp", new EdrCubeRequest { Bbox = "0,0,1,1", ResolutionX = 0 }));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task OversizedResponse_ThrowsHonuaHttpException()
    {
        using var handler = new StubHandler(_ => Json("{\"title\":\"" + new string('a', 200) + "\"}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEdrClient(http, new HonuaEdrClientOptions { MaxResponseBytes = 32 });

        await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetLandingPageAsync());
    }

    private static HttpResponseMessage Json(string body, string mediaType = "application/json")
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
