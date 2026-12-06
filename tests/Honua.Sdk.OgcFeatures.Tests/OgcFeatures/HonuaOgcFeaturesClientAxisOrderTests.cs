// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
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

    [Fact]
    public async Task GetItemsAsync_SharedAbstraction_OtherLatitudeFirstCrsThrowsBeforeRequest()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => throw new InvalidOperationException("HTTP should not be called."));

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { CollectionId = "0" },
                OutputCrs = "EPSG:4269",
            }));

        Assert.Contains("EPSG:4269", ex.Message, StringComparison.Ordinal);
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
