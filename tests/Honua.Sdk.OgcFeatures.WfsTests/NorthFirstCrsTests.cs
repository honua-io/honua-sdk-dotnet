// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Web;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class NorthFirstCrsTests
{
    [Theory]
    [InlineData("EPSG:3851", "3851")]
    [InlineData("urn:ogc:def:crs:EPSG::3851", "3851")]
    [InlineData("EPSG:4269", "4269")]
    public async Task Query_NorthFirstCrs_SendsTheDeclaredOrderAndReturnsEastingFirst(string crs, string code)
    {
        var sent = new List<string?>();
        using var handler = new MockHttpHandler(request =>
        {
            var parameters = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            sent.Add($"{parameters["SRSNAME"]} {parameters["BBOX"]}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Rows(code), Encoding.UTF8, "application/geo+json"),
            });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWfsClient(http);
        var query = new FeatureQueryRequest
        {
            Source = new FeatureSource { TypeName = "ns:parks" },
            Bbox = new FeatureBoundingBox { MinX = 1.5, MinY = 50, MaxX = 2, MaxY = 60.25, Crs = crs },
            OutputCrs = crs,
        };

        var result = await client.QueryAsync(query);
        var page = await client.QueryPagesAsync(query).SingleAsync();

        var uri = $"http://www.opengis.net/def/crs/EPSG/0/{code}";
        Assert.All(sent, request => Assert.Equal($"{uri} 50,1.5,60.25,2,{uri}", request));
        Assert.Equal($"EPSG:{code}", result.Crs);
        Assert.Equal($"EPSG:{code}", page.Crs);
        Assert.Equal("[1.75,55]", CoordinatesOf(result));
        Assert.Equal("[1.75,55]", CoordinatesOf(page));
    }

    private static string CoordinatesOf(FeatureQueryResult result)
        => Assert.Single(result.Features).Geometry!.Value.GetProperty("coordinates").GetRawText();

    private static string Rows(string code) => $$$"""
        {"type":"FeatureCollection","numberMatched":1,
        "crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::{{{code}}}"}},
        "features":[{"type":"Feature","id":"parks.1","geometry":{"type":"Point","coordinates":[1.75,55]},"properties":{}}]}
        """;
}
