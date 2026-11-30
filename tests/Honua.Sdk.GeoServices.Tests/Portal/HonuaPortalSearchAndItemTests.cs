// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.Portal;

public sealed class HonuaPortalSearchAndItemTests
{
    [Fact]
    public async Task SearchPagesAsync_TraversesNextStartUntilMinusOne()
    {
        var requestedUris = new List<Uri>();
        var call = 0;

        using var handler = new MockHttpHandler(req =>
        {
            requestedUris.Add(req.RequestUri!);
            Assert.Equal("Bearer search-tok", req.Headers.Authorization?.ToString());
            call++;
            var json = call switch
            {
                1 => """
                    {
                      "query": "type:\"Feature Service\"",
                      "total": 3,
                      "start": 1,
                      "num": 2,
                      "nextStart": 3,
                      "results": [
                        {"id":"svc-a","owner":"honua","created":1700000000000,"modified":1700000001000,"type":"Feature Service","title":"A","url":"https://honua.example/rest/services/a/FeatureServer","access":"public"},
                        {"id":"svc-b","owner":"honua","created":1700000000000,"modified":1700000001000,"type":"Feature Service","title":"B","url":"https://honua.example/rest/services/b/FeatureServer","access":"org"}
                      ]
                    }
                    """,
                _ => """
                    {
                      "query": "type:\"Feature Service\"",
                      "total": 3,
                      "start": 3,
                      "num": 1,
                      "nextStart": -1,
                      "results": [
                        {"id":"svc-c","owner":"honua","created":1700000000000,"modified":1700000001000,"type":"Feature Service","title":"C","url":"https://honua.example/rest/services/c/FeatureServer","access":"private"}
                      ]
                    }
                    """,
            };
            return Task.FromResult(HonuaPortalClientTests.JsonResponse(json));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);
        client.SetToken("search-tok");

        var pages = new List<PortalSearchResponse>();
        await foreach (var page in client.SearchPagesAsync(new PortalSearchRequest
        {
            Query = """type:"Feature Service" """,
            Num = 2,
            SortField = "title",
            SortOrder = "asc",
        }))
        {
            pages.Add(page);
        }

        Assert.Equal(2, pages.Count);
        Assert.True(pages[0].HasMore);
        Assert.False(pages[1].HasMore);
        Assert.Equal(["svc-a", "svc-b", "svc-c"], pages.SelectMany(p => p.Results).Select(r => r.Id).ToArray());
        Assert.Contains("start=1&num=2", requestedUris[0].Query, StringComparison.Ordinal);
        Assert.Contains("sortField=title&sortOrder=asc", requestedUris[0].Query, StringComparison.Ordinal);
        Assert.Contains("start=3&num=2", requestedUris[1].Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchPagesAsync_ThrowsOnNonAdvancingNextStartAndValidatesPagingBounds()
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("""
            {"query":"","total":10,"start":1,"num":1,"nextStart":1,"results":[]}
            """)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.SearchAsync(new PortalSearchRequest { Start = 0 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.SearchAsync(new PortalSearchRequest { Num = 0 }));

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in client.SearchPagesAsync(new PortalSearchRequest { Num = 1 }))
            {
            }
        });
    }

    [Fact]
    public async Task GetItemAndDataAsync_ParsesItemFieldsAndEscapesItemId()
    {
        var requestedPaths = new List<string>();
        using var handler = new MockHttpHandler(req =>
        {
            requestedPaths.Add(req.RequestUri!.AbsolutePath);
            if (req.RequestUri.AbsolutePath.EndsWith("/data", StringComparison.Ordinal))
            {
                return Task.FromResult(HonuaPortalClientTests.JsonResponse("""{"operationalLayers":[{"id":"layer-0"}]}"""));
            }

            return Task.FromResult(HonuaPortalClientTests.JsonResponse("""
                {
                  "id": "svc-portal_public-feature",
                  "owner": "honua",
                  "created": 1700000000000,
                  "modified": 1700000005000,
                  "type": "Feature Service",
                  "typeKeywords": ["Data", "Service", "Feature Service"],
                  "title": "Portal Public",
                  "snippet": "Public snippet",
                  "description": "Public description",
                  "tags": ["public", "compat"],
                  "url": "https://honua.example/rest/services/portal_public/FeatureServer",
                  "access": "public",
                  "extent": [[-122.45, 37.74], [-122.38, 37.80]],
                  "spatialReference": {"wkid": 4326, "latestWkid": 4326},
                  "culture": "en-us",
                  "numComments": 0,
                  "numViews": 5
                }
                """));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);

        var item = await client.GetItemAsync("svc-portal_public-feature");
        using var data = await client.GetItemDataAsync("svc-portal_public-feature");

        Assert.Equal("svc-portal_public-feature", item.Id);
        Assert.Equal("Feature Service", item.Type);
        Assert.Equal("public", item.Access);
        Assert.Equal("4326", item.SpatialReference);
        Assert.Equal(2, item.Extent.Count);
        Assert.Equal(-122.45, item.Extent[0][0]);
        Assert.Equal(37.80, item.Extent[1][1]);
        Assert.Equal(["public", "compat"], item.Tags);
        Assert.Equal("layer-0", data.RootElement.GetProperty("operationalLayers")[0].GetProperty("id").GetString());
        Assert.Equal(["/sharing/rest/content/items/svc-portal_public-feature", "/sharing/rest/content/items/svc-portal_public-feature/data"], requestedPaths);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemAsync("../secret"));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemAsync("a/b"));
    }

    [Fact]
    public async Task ProtocolErrorEnvelopes_MapHttp200AndNon2xxToHonuaPortalException()
    {
        using var envelope200Handler = new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("""
            {"error":{"code":498,"message":"Invalid token.","details":["Token expired."]}}
            """, HttpStatusCode.OK)));
        using var envelope200Http = new HttpClient(envelope200Handler) { BaseAddress = new Uri("https://honua.example") };
        var envelope200Client = new HonuaPortalClient(envelope200Http);

        var ex200 = await Assert.ThrowsAsync<HonuaPortalException>(() => envelope200Client.GetPortalSelfAsync());
        Assert.IsAssignableFrom<HonuaException>(ex200);
        Assert.Equal(498, ex200.PortalErrorCode);
        Assert.Equal((HttpStatusCode)498, ex200.StatusCode);
        Assert.Equal("Invalid token.", ex200.Message);
        Assert.Equal(["Token expired."], ex200.Details);

        using var notFoundHandler = new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse("""
            {"error":{"code":404,"message":"Item does not exist or is inaccessible.","details":["not-found"]}}
            """, HttpStatusCode.NotFound, TimeSpan.FromSeconds(12))));
        using var notFoundHttp = new HttpClient(notFoundHandler) { BaseAddress = new Uri("https://honua.example") };
        var notFoundClient = new HonuaPortalClient(notFoundHttp);

        var ex404 = await Assert.ThrowsAsync<HonuaPortalException>(() => notFoundClient.GetItemAsync("missing"));
        Assert.Equal(HttpStatusCode.NotFound, ex404.StatusCode);
        Assert.Equal(404, ex404.PortalErrorCode);
        Assert.Equal("Item does not exist or is inaccessible.", ex404.Message);
        Assert.Equal(["not-found"], ex404.Details);
        Assert.Equal(TimeSpan.FromSeconds(12), ex404.RetryAfter);

        using var plainErrorHandler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("bad gateway", Encoding.UTF8, "text/plain"),
        }));
        using var plainErrorHttp = new HttpClient(plainErrorHandler) { BaseAddress = new Uri("https://honua.example") };
        var plainErrorClient = new HonuaPortalClient(plainErrorHttp);
        var ex502 = await Assert.ThrowsAsync<HonuaPortalException>(() => plainErrorClient.GetInfoAsync());
        Assert.Equal(HttpStatusCode.BadGateway, ex502.StatusCode);
        Assert.Null(ex502.PortalErrorCode);
        Assert.Equal(502, ex502.HttpStatus);
        Assert.Equal(502, ex502.ProblemDetails?.Status);

        using var oversizedHandler = new MockHttpHandler(_ => Task.FromResult(HonuaPortalClientTests.JsonResponse(new string('a', 256))));
        using var oversizedHttp = new HttpClient(oversizedHandler) { BaseAddress = new Uri("https://honua.example") };
        var oversizedClient = new HonuaPortalClient(oversizedHttp, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example"),
            MaxResponseBytes = 32,
        });
        await Assert.ThrowsAsync<HonuaPortalException>(() => oversizedClient.GetInfoAsync());
    }
}
