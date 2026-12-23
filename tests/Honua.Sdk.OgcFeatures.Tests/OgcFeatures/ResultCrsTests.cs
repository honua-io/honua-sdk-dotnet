// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class ResultCrsTests
{
    [Theory]
    [InlineData("<http://www.opengis.net/def/crs/EPSG/0/3857>", "EPSG:3857", "EPSG:3857")]
    [InlineData("<http://www.opengis.net/def/crs/OGC/1.3/CRS84>", "EPSG:3857", "EPSG:4326")]
    [InlineData("<https://example.test/crs/site>", null, "https://example.test/crs/site")]
    [InlineData(null, null, "EPSG:4326")]
    [InlineData(null, "EPSG:4326", "EPSG:4326")]
    [InlineData(null, "EPSG:3857", null)]
    public async Task Items_StateTheCrsThatTheServerReturned(string? contentCrs, string? requested, string? stated)
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(Reply(contentCrs)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaOgcFeaturesClient(http);
        var request = new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "parks" }, OutputCrs = requested };
        var items = new OgcItemsParams { Crs = requested };

        Assert.Equal(stated, (await client.QueryAsync(request)).Crs);
        Assert.Equal(stated, (await client.QueryPagesAsync(request).SingleAsync()).Crs);
        Assert.Equal(stated, (await client.GetItemsAsync("parks", items)).Crs);
        Assert.Equal(stated, (await client.GetItemsPagesAsync("parks", items).SingleAsync()).Crs);
    }

    [Fact]
    public async Task LatitudeFirstReply_IsNamedByItsAxisOrder()
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(Reply("<http://www.opengis.net/def/crs/EPSG/0/4326>")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaOgcFeaturesClient(http);

        Assert.Equal("EPSG:4326", (await client.QueryAsync(new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "parks" } })).Crs);
        Assert.Equal("http://www.opengis.net/def/crs/EPSG/0/4326", (await client.GetItemsAsync("parks")).Crs);
    }

    private static HttpResponseMessage Reply(string? contentCrs)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"type":"FeatureCollection","features":[],"numberMatched":0}""", Encoding.UTF8, "application/geo+json"),
        };
        if (contentCrs is not null)
        {
            response.Headers.Add("Content-Crs", contentCrs);
        }

        return response;
    }
}
