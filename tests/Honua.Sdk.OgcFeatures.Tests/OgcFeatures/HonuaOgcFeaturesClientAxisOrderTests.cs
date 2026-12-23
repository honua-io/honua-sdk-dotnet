// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public class HonuaOgcFeaturesClientAxisOrderTests
{
    [Theory]
    [InlineData("EPSG:4326")]
    [InlineData("http://www.opengis.net/def/crs/EPSG/0/4326")]
    [InlineData("urn:ogc:def:crs:EPSG::4326")]
    public async Task GetItemsAsync_SharedAbstraction_Wgs84RequestsCrs84SoPositionsStayLongitudeFirst(string wgs84)
    {
        string? capturedUrl = null;
        var json = """
        {
            "type": "FeatureCollection",
            "features": [
                { "type": "Feature", "id": 1, "geometry": { "type": "Point", "coordinates": [-157.8, 21.3] }, "properties": {} }
            ]
        }
        """;
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            capturedUrl = WebUtility.UrlDecode(req.RequestUri?.ToString());
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(json));
        });

        var result = await ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { CollectionId = "0" },
            Bbox = new FeatureBoundingBox { MinX = -158, MinY = 21, MaxX = -157, MaxY = 22, Crs = wgs84 },
            OutputCrs = wgs84,
        });

        Assert.NotNull(capturedUrl);
        Assert.Contains("bbox=-158,21,-157,22", capturedUrl);
        Assert.Contains("bbox-crs=http://www.opengis.net/def/crs/OGC/1.3/CRS84", capturedUrl);
        Assert.Contains("&crs=http://www.opengis.net/def/crs/OGC/1.3/CRS84", capturedUrl);
        Assert.DoesNotContain("4326", capturedUrl);
        var coordinates = result.Features[0].Geometry!.Value.GetProperty("coordinates");
        Assert.Equal(-157.8, coordinates[0].GetDouble());
        Assert.Equal(21.3, coordinates[1].GetDouble());
    }

    [Theory]
    [InlineData("EPSG:3851", "3851")]
    [InlineData("urn:ogc:def:crs:EPSG::3851", "3851")]
    [InlineData("http://www.opengis.net/def/crs/EPSG/0/3851", "3851")]
    [InlineData("EPSG:4269", "4269")]
    public async Task Query_NorthFirstOutputCrs_ReturnsEastingFirst(string requested, string code)
    {
        const string rows = """
            {"type":"FeatureCollection","features":[
            {"type":"Feature","id":1,"geometry":{"type":"Point","coordinates":[5400000.25,1800000.5,7]},"properties":{}},
            {"type":"Feature","id":2,"geometry":{"type":"GeometryCollection","bbox":[1,2,3,4],"geometries":[
              {"type":"Polygon","coordinates":[[[1,2],[3,2],[3,4],[1,2]]]}]},"properties":{}},
            {"type":"Feature","id":3,"geometry":{"type":"Point","bbox":[1,2,3,4,5,6],"coordinates":[]},"properties":{}},
            {"type":"Feature","id":4,"geometry":null,"properties":{}}]}
            """;
        string? address = null;
        var client = TestHelpers.CreateOgcFeaturesClient(request =>
        {
            address = WebUtility.UrlDecode(request.RequestUri!.Query);
            return Task.FromResult(Reply(rows, $"<http://www.opengis.net/def/crs/EPSG/0/{code}>"));
        });
        var query = new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "0" }, OutputCrs = requested };

        var result = await client.QueryAsync(query);
        var page = await client.QueryPagesAsync(query).SingleAsync();

        Assert.Contains($"crs=http://www.opengis.net/def/crs/EPSG/0/{code}", address, StringComparison.Ordinal);
        Assert.Equal($"EPSG:{code}", result.Crs);
        Assert.Equal(
            [
                """{"type":"Point","coordinates":[1800000.5,5400000.25,7]}""",
                """{"type":"GeometryCollection","bbox":[2,1,4,3],"geometries":[{"type":"Polygon","coordinates":[[[2,1],[2,3],[4,3],[2,1]]]}]}""",
                """{"type":"Point","bbox":[2,1,3,5,4,6],"coordinates":[]}""",
                null,
            ],
            result.Features.Select(row => row.Geometry is { ValueKind: JsonValueKind.Object } geometry ? geometry.GetRawText() : null));
        Assert.Equal(result.Features.Select(RawGeometry), page.Features.Select(RawGeometry));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("<https://example.test/crs/site>")]
    public async Task Query_NorthFirstOutputCrs_ServerDoesNotNameAKnownSystem_Throws(string? contentCrs)
    {
        const string rows = """{"type":"FeatureCollection","features":[{"type":"Feature","id":1,"geometry":{"type":"Point","coordinates":[1,2]},"properties":{}}]}""";
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(Reply(rows, contentCrs)));

        var error = await Assert.ThrowsAsync<HonuaHttpException>(() => client.QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { CollectionId = "0" },
            OutputCrs = "EPSG:3851",
        }));

        Assert.Equal(HonuaFailureKind.InvalidResponse, error.FailureKind);
        Assert.Contains("EPSG:3851", error.Message, StringComparison.Ordinal);
    }

    private static string? RawGeometry(FeatureRecord row) => row.Geometry?.GetRawText();

    private static HttpResponseMessage Reply(string rows, string? contentCrs)
    {
        var response = TestHelpers.CreateRawJsonResponse(rows);
        if (contentCrs is not null)
        {
            response.Headers.Add("Content-Crs", contentCrs);
        }

        return response;
    }

    [Fact]
    public async Task GetItemsAsync_SharedAbstraction_ProjectedCrsIsSentUnchanged()
    {
        string? capturedUrl = null;
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            capturedUrl = WebUtility.UrlDecode(req.RequestUri?.ToString());
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""{ "type": "FeatureCollection", "features": [] }"""));
        });

        await ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { CollectionId = "0" },
            OutputCrs = "http://www.opengis.net/def/crs/EPSG/0/3857",
        });

        Assert.Contains("crs=http://www.opengis.net/def/crs/EPSG/0/3857", capturedUrl);
    }
}
