// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class ResultCrsTests
{
    private const string NamedCrs = ""","crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::2264"}}""";

    [Theory]
    [InlineData(NamedCrs, "EPSG:2264", "EPSG:2264")]
    [InlineData(NamedCrs, null, "EPSG:2264")]
    [InlineData("", null, "EPSG:4326")]
    [InlineData("", "EPSG:4326", "EPSG:4326")]
    [InlineData("", "EPSG:3857", null)]
    public async Task Features_StateTheCrsThatTheServerReturned(string member, string? requested, string? stated)
    {
        using var client = Client(member, out var http);
        using var _ = http;
        var wfs = new HonuaWfsClient(http);
        var request = new FeatureQueryRequest { Source = new FeatureSource { TypeName = "ns:parks" }, OutputCrs = requested };

        Assert.Equal(stated, (await wfs.QueryAsync(request)).Crs);
        Assert.Equal(stated, (await wfs.QueryPagesAsync(request).SingleAsync()).Crs);
    }

    [Fact]
    public async Task Features_LatitudeFirstNameWithoutAReply_StaysUnknown()
    {
        using var client = Client("", out var http);
        using var _ = http;
        var request = new GetFeaturesRequest { TypeNames = "ns:parks", SrsName = "urn:ogc:def:crs:EPSG::4326" };

        Assert.Null((await new HonuaWfsClient(http).GetFeaturesAsync(request)).Crs);
    }

    private static MockHttpHandler Client(string member, out HttpClient http)
    {
        var handler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $$"""{"type":"FeatureCollection","numberMatched":0,"features":[]{{member}}}""", Encoding.UTF8, "application/geo+json"),
        }));
        http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        return handler;
    }
}
