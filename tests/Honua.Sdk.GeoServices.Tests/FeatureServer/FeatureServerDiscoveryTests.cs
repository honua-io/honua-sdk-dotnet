// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.GeoServices.FeatureServer;
using Xunit;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class FeatureServerDiscoveryTests
{
    [Fact]
    public async Task ListLayersAsync_FollowsFoldersIgnoresCyclesAndFiltersServiceType()
    {
        var requested = new List<string>();
        using var handler = new StubHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            requested.Add(path);
            return path switch
            {
                "/rest/services" => Json("""{"folders":["Utilities","Utilities",".","a/.."],"services":[{"name":"Parks","type":"FeatureServer"},{"name":"Basemap","type":"MapServer"}]}"""),
                "/rest/services/Utilities" => Json("""{"folders":[],"services":[{"name":"Utilities/Water","type":"FeatureServer"}]}"""),
                "/rest/services/Parks/FeatureServer" => Json("""{"layers":[{"id":0,"name":"City Parks","geometryType":"esriGeometryPolygon"}]}"""),
                "/rest/services/Utilities/Water/FeatureServer" => Json("""{"layers":[{"id":2,"name":"Hydrants","geometryType":"esriGeometryPoint"}]}"""),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example/") };
        var client = new HonuaFeatureServerClient(http);

        var layers = await client.ListLayersAsync();

        Assert.Equal(2, layers.Count);
        Assert.Equal(("Parks", 0, "City Parks", "esriGeometryPolygon"), (layers[0].ServiceId, layers[0].LayerId, layers[0].Name, layers[0].GeometryType));
        Assert.Equal(("Utilities/Water", 2, "Hydrants", "esriGeometryPoint"), (layers[1].ServiceId, layers[1].LayerId, layers[1].Name, layers[1].GeometryType));
        Assert.DoesNotContain("/rest/services/Basemap/MapServer", requested);
    }

    [Fact]
    public async Task ListServicesAsync_RejectsDotSegmentFolder()
    {
        using var handler = new StubHandler(_ => Json("{}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example/") };
        var client = new HonuaFeatureServerClient(http);

        await Assert.ThrowsAsync<ArgumentException>(() => client.ListServicesAsync("../admin"));
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
