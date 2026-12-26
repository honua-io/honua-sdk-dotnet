// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Coverages.Elevation;
using Xunit;

namespace Honua.Sdk.Coverages.Tests.Elevation;

public sealed class HonuaElevationClientTests
{
    [Fact]
    public async Task ValueAndProfile_ParseExactServerResponses()
    {
        var seenPaths = new List<string>();
        using var handler = new StubHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            return req.RequestUri.AbsolutePath switch
            {
                "/elevation/dem-1/value" => Json("""{"datasetId":"dem-1","layerId":4,"elevation":123.5,"noData":false,"outOfBounds":false,"x":-157.8,"y":21.3,"querySrid":4326,"mosaicRule":"newest","source":{"rasterIds":[10],"rasterCount":1,"sourceSrid":4326,"sourceCrs":"EPSG:4326","band":1}}"""),
                "/elevation/dem-1/profile" => Json("""{"datasetId":"dem-1","layerId":4,"sampleCount":2,"lineLengthMeters":150.2,"lineSrid":4326,"mosaicRule":"average","isAllNoData":false,"samples":[{"distanceMeters":0,"elevation":10,"noData":false},{"distanceMeters":150.2,"elevation":null,"noData":true}],"source":{"rasterIds":[10],"rasterCount":1,"band":1}}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaElevationClient(http);

        var value = await client.GetValueAsync("dem-1", new ElevationValueRequest { X = -157.8, Y = 21.3, Srid = "4326", MosaicRule = "newest" });
        var profile = await client.GetProfileAsync("dem-1", new ElevationProfileRequest
        {
            LineWkt = "LINESTRING(-157.8 21.3, -157.7 21.4)",
            SampleCount = 2,
            IntervalMeters = 50,
            MosaicRule = "average",
        });

        Assert.Equal(123.5, value.Elevation);
        Assert.False(value.NoData);
        Assert.Equal("EPSG:4326", value.Source?.SourceCrs);
        Assert.Equal(2, profile.Samples.Count);
        Assert.True(profile.Samples[1].NoData);
        Assert.Contains("/elevation/dem-1/value?x=-157.8&y=21.3&srid=4326&mosaicRule=newest", seenPaths[0], StringComparison.Ordinal);
        Assert.Contains("/elevation/dem-1/profile?", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("sampleCount=2", seenPaths[1], StringComparison.Ordinal);
        Assert.Contains("interval=50", seenPaths[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidCoordinatesAndProfileOptions_AreRejectedBeforeSending()
    {
        var calls = 0;
        using var handler = new StubHandler(_ => { calls++; return new HttpResponseMessage(HttpStatusCode.OK); });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaElevationClient(http);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetValueAsync("dem-1", new ElevationValueRequest { X = double.NaN, Y = 0 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetProfileAsync("dem-1", new ElevationProfileRequest { LineWkt = "LINESTRING(0 0, 1 1)", SampleCount = 1 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetProfileAsync("dem-1", new ElevationProfileRequest { LineWkt = "LINESTRING(0 0, 1 1)", IntervalMeters = 0 }));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task OversizedResponse_ThrowsHonuaHttpException()
    {
        using var handler = new StubHandler(_ => Json("{\"datasetId\":\"" + new string('a', 200) + "\"}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaElevationClient(http, maxResponseBytes: 32);

        await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetValueAsync("dem-1", new ElevationValueRequest { X = 0, Y = 0 }));
    }

    [Fact]
    public async Task SampleElevationAsync_PointsRespectIncludeNoData()
    {
        var call = 0;
        using var handler = new StubHandler(_ => call++ == 0
            ? Json("""{"datasetId":"alps-dem","layerId":4,"elevation":1423.5,"noData":false,"outOfBounds":false,"x":7.65,"y":45.97,"querySrid":4326,"mosaicRule":"newest","source":{"rasterIds":[10],"rasterCount":1,"verticalUnit":"meters","verticalDatum":"EGM96","band":1}}""")
            : Json("""{"datasetId":"alps-dem","layerId":4,"elevation":null,"noData":true,"outOfBounds":false,"x":7.0,"y":45.0,"querySrid":4326,"mosaicRule":"newest","source":{"rasterIds":[10],"rasterCount":1,"band":1}}"""));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        IHonuaElevationDataClient client = new HonuaElevationClient(http);

        Assert.Equal("honua-elevation", client.ProviderName);
        Assert.True(client.ElevationCapabilities.SupportsPointSampling);
        Assert.True(client.ElevationCapabilities.SupportsProfileSampling);
        Assert.False(client.ElevationCapabilities.SupportsOutputUnits);
        Assert.False(client.ElevationCapabilities.SupportsVerticalDatum);
        Assert.False(client.ElevationCapabilities.SupportsResolutionMetadata);

        var filtered = await client.SampleElevationAsync(new ElevationSamplingRequest
        {
            Source = new SpatialDataSource { DatasetId = "alps-dem" },
            Points =
            [
                SpatialDataPoint.FromLongitudeLatitude(7.65, 45.97, "p1"),
                SpatialDataPoint.FromLongitudeLatitude(7.0, 45.0, "p2"),
            ],
            IncludeNoData = false,
        });

        Assert.True(filtered.Succeeded);
        var single = Assert.Single(filtered.Samples);
        Assert.Equal("p1", single.Location.PointId);
        Assert.Equal(1423.5, single.Elevation);
        Assert.Equal("meters", single.Unit);
        Assert.Equal("EGM96", single.VerticalDatum);

        call = 0;
        var withNoData = await client.SampleElevationAsync(new ElevationSamplingRequest
        {
            Source = new SpatialDataSource { DatasetId = "alps-dem" },
            Points =
            [
                SpatialDataPoint.FromLongitudeLatitude(7.65, 45.97, "p1"),
                SpatialDataPoint.FromLongitudeLatitude(7.0, 45.0, "p2"),
            ],
            IncludeNoData = true,
        });

        Assert.Equal(2, withNoData.Samples.Count);
        Assert.True(withNoData.Samples[1].IsNoData);
        Assert.Null(withNoData.Samples[1].Elevation);
    }

    [Fact]
    public async Task SampleElevationAsync_SupportsGeoJsonAndEsriPathProfiles()
    {
        var seenPaths = new List<string>();
        using var handler = new StubHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            return Json("""{"datasetId":"alps-dem","layerId":4,"sampleCount":3,"lineLengthMeters":1200.5,"lineSrid":4326,"mosaicRule":"newest","isAllNoData":false,"samples":[{"distanceMeters":0,"elevation":500,"noData":false},{"distanceMeters":600.25,"elevation":null,"noData":true},{"distanceMeters":1200.5,"elevation":812.25,"noData":false}],"source":{"rasterIds":[10],"rasterCount":1,"band":1}}""");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaElevationClient(http);

        using var geoJson = JsonDocument.Parse("""{"type":"LineString","coordinates":[[7.6,45.9],[7.7,46.0]]}""");
        var geoResult = await client.SampleElevationAsync(new ElevationSamplingRequest
        {
            Source = new SpatialDataSource { DatasetId = "alps-dem" },
            PathGeometry = geoJson.RootElement.Clone(),
            PathCrs = "EPSG:4326",
            SampleDistance = 600.25,
            IncludeNoData = true,
        });

        Assert.Equal(3, geoResult.Samples.Count);
        Assert.Equal(0.0, geoResult.Samples[0].DistanceAlong);
        Assert.True(geoResult.Samples[1].IsNoData);
        Assert.Equal(812.25, geoResult.Samples[2].Elevation);

        using var pathsJson = JsonDocument.Parse("""{"paths":[[[7.6,45.9],[7.7,46.0]]]}""");
        var pathsResult = await client.SampleElevationAsync(new ElevationSamplingRequest
        {
            Source = new SpatialDataSource { CollectionId = "alps-dem" },
            PathGeometry = pathsJson.RootElement.Clone(),
            IncludeNoData = false,
        });

        Assert.Equal(2, pathsResult.Samples.Count);
        var pathQuery = Uri.UnescapeDataString(seenPaths[1]);
        Assert.Contains("LINESTRING (7.6 45.9, 7.7 46)", pathQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SampleElevationAsync_RejectsMissingSourceAndEmptyRequest()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaElevationClient(http);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.SampleElevationAsync(new ElevationSamplingRequest { Source = new SpatialDataSource() }));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.SampleElevationAsync(new ElevationSamplingRequest { Source = new SpatialDataSource { DatasetId = "alps-dem" } }));
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
