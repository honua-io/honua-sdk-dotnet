// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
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

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
