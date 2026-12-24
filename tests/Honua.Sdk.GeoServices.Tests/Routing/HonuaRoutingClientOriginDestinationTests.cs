// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Routing;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.Routing;

public sealed class HonuaRoutingClientOriginDestinationTests
{
    private const string DefaultNoLinesResponseJson = """
        {
          "odLines": {
            "features": [
              {
                "attributes": {
                  "OriginID": 1,
                  "DestinationID": 2,
                  "DestinationRank": 1,
                  "Total_Time": 8.5,
                  "Total_Distance": 3200.25
                }
              }
            ]
          }
        }
        """;

    private const string StraightLinesResponseJson = """
        {
          "odLines": {
            "geometryType": "esriGeometryPolyline",
            "spatialReference": { "wkid": 3857 },
            "features": [
              {
                "geometry": { "paths": [[[-157.8583, 21.3069], [-157.80, 21.28]]] },
                "attributes": {
                  "OriginID": 1,
                  "DestinationID": 1,
                  "DestinationRank": 1,
                  "Total_Time": 12.0,
                  "Total_Distance": 5100.0
                }
              }
            ]
          },
          "messages": [{ "type": 50, "description": "Partial reachability." }]
        }
        """;

    [Fact]
    public void Capabilities_AdvertiseOriginDestinationCostMatrixSupport()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse("{}")));
        Assert.True(client.Capabilities.SupportsOriginDestinationCostMatrix);
    }

    [Fact]
    public async Task SolveOriginDestinationCostMatrixAsync_PostsDefaultNoLinesPayloadAndParsesEntries()
    {
        HttpMethod? method = null;
        Uri? uri = null;
        Dictionary<string, string>? form = null;
        var client = CreateClient(async (request, ct) =>
        {
            method = request.Method;
            uri = request.RequestUri;
            form = await ReadFormAsync(request, ct);
            return JsonResponse(DefaultNoLinesResponseJson);
        });

        var result = await client.SolveOriginDestinationCostMatrixAsync(
            [RoutingLocation.FromLongitudeLatitude(-157.8583, 21.3069, "Depot")],
            [
                RoutingLocation.FromLongitudeLatitude(-157.82, 21.29, "Site A"),
                RoutingLocation.FromLongitudeLatitude(-157.80, 21.28, "Site B")
            ]);

        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("http://localhost:5000/rest/services/Routing/NAServer/ODCostMatrix/solveODCostMatrix", uri?.ToString());
        Assert.NotNull(form);
        Assert.Equal("json", form["f"]);
        Assert.Equal("esriNAODOutputNoLines", form["outputType"]);
        Assert.True(form.ContainsKey("origins"));
        Assert.True(form.ContainsKey("destinations"));

        var entry = Assert.Single(result.Entries);
        Assert.Equal(1, entry.OriginId);
        Assert.Equal(2, entry.DestinationId);
        Assert.Equal(1, entry.DestinationRank);
        Assert.Equal(TimeSpan.FromMinutes(8.5), entry.TotalTime);
        Assert.Equal(3200.25, entry.TotalDistance);
        Assert.Null(entry.Paths);
        Assert.Null(result.SpatialReferenceWkid);
        Assert.Empty(result.Messages);
    }

    [Fact]
    public async Task SolveOriginDestinationCostMatrixAsync_SendsAllOptionsAndParsesStraightLinesAndMessages()
    {
        Uri? uri = null;
        Dictionary<string, string>? form = null;
        var client = CreateClient(async (request, ct) =>
        {
            uri = request.RequestUri;
            form = await ReadFormAsync(request, ct);
            return JsonResponse(StraightLinesResponseJson);
        });

        var result = await client.SolveOriginDestinationCostMatrixAsync(CreateCustomStraightLineRequest());

        Assert.Equal("http://localhost:5000/rest/services/Transport/Custom%20Routing/NAServer/MatrixLayer/solveODCostMatrix", uri?.AbsoluteUri);
        Assert.NotNull(form);
        Assert.Equal("esriNAODOutputStraightLines", form["outputType"]);
        Assert.Equal("25.5", form["defaultCutoff"]);
        Assert.Equal("3", form["defaultTargetDestinationCount"]);
        Assert.Equal("3857", form["outSR"]);
        Assert.Equal("Driving Time", form["travelMode"]);
        Assert.Equal("TravelTime", form["impedanceAttributeName"]);
        Assert.True(form.ContainsKey("barriers"));

        Assert.Equal(3857, result.SpatialReferenceWkid);
        var entry = Assert.Single(result.Entries);
        Assert.NotNull(entry.Paths);
        Assert.Equal(-157.8583, entry.Paths![0][0].Longitude);
        Assert.Equal(21.28, entry.Paths[0][1].Latitude);
        var message = Assert.Single(result.Messages);
        Assert.Equal(50, message.Type);
        Assert.Equal("Partial reachability.", message.Description);
    }

    [Fact]
    public async Task SolveOriginDestinationCostMatrixAsync_ValidatesInputsAndOptions()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse("{}")));
        var point = RoutingLocation.FromLongitudeLatitude(-157.85, 21.30);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SolveOriginDestinationCostMatrixAsync([], [point]));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SolveOriginDestinationCostMatrixAsync([point], []));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.SolveOriginDestinationCostMatrixAsync(CreateRequestWithOptions(point, new() { DefaultCutoff = 0 })));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.SolveOriginDestinationCostMatrixAsync(CreateRequestWithOptions(point, new() { TargetDestinationCount = 0 })));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.SolveOriginDestinationCostMatrixAsync(CreateRequestWithOptions(point, new() { OutSpatialReferenceWkid = -1 })));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.SolveOriginDestinationCostMatrixAsync(CreateRequestWithOptions(point, new() { OutputType = (OriginDestinationOutputType)99 })));
    }

    [Fact]
    public async Task SolveOriginDestinationCostMatrixAsync_ThrowsOnServerError()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(
            """{"error":{"code":400,"message":"OD cost matrix unsupported"}}""",
            HttpStatusCode.BadRequest)));

        var point = RoutingLocation.FromLongitudeLatitude(-157.85, 21.30);
        await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.SolveOriginDestinationCostMatrixAsync([point], [point]));
    }

    [Fact]
    public async Task InterfaceDefaultImplementation_ThrowsNotSupportedException()
    {
        IHonuaRoutingClient stub = new MinimalRoutingClient();
        var point = RoutingLocation.FromLongitudeLatitude(-157.85, 21.30);
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            stub.SolveOriginDestinationCostMatrixAsync(CreateRequestWithOptions(point, new())));
    }

    private static OriginDestinationCostMatrixRequest CreateCustomStraightLineRequest() => new()
    {
        Origins = [RoutingLocation.FromLongitudeLatitude(-157.8583, 21.3069)],
        Destinations = [RoutingLocation.FromLongitudeLatitude(-157.80, 21.28)],
        Options = new OriginDestinationCostMatrixOptions
        {
            ServiceId = "Transport/Custom Routing",
            OriginDestinationLayerName = "MatrixLayer",
            OutputType = OriginDestinationOutputType.StraightLines,
            DefaultCutoff = 25.5,
            TargetDestinationCount = 3,
            OutSpatialReferenceWkid = 3857,
            TravelMode = "Driving Time",
            PointBarriers = [RoutingLocation.FromLongitudeLatitude(-157.83, 21.29, "Closure")],
            AdditionalParameters = new Dictionary<string, string?> { ["impedanceAttributeName"] = "TravelTime" }
        }
    };

    private static OriginDestinationCostMatrixRequest CreateRequestWithOptions(
        RoutingLocation point,
        OriginDestinationCostMatrixOptions options) => new()
        {
            Origins = [point],
            Destinations = [point],
            Options = options
        };

    private static HonuaRoutingClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        var options = new HonuaGeoServicesClientOptions { BaseAddress = new Uri("http://localhost:5000") };
        var httpClient = new HttpClient(new MockHttpHandler(req => handler(req, CancellationToken.None)))
        {
            BaseAddress = options.BaseAddress
        };
        return new HonuaRoutingClient(httpClient, options);
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode statusCode = HttpStatusCode.OK)
        => new(statusCode) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static async Task<Dictionary<string, string>> ReadFormAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var raw = await request.Content!.ReadAsStringAsync(ct);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in raw.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString((idx >= 0 ? pair[..idx] : pair).Replace('+', ' '));
            var value = idx >= 0 ? Uri.UnescapeDataString(pair[(idx + 1)..].Replace('+', ' ')) : string.Empty;
            values[key] = value;
        }

        return values;
    }

    private sealed class MinimalRoutingClient : IHonuaRoutingClient
    {
        public string ProviderName => "stub";
        public RoutingCapabilities Capabilities => new();
        public Task<RouteServiceMetadata> GetServiceMetadataAsync(RouteServiceMetadataRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<RouteResult> GetDirectionsAsync(RouteDirectionsRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<RouteResult> OptimizeRouteAsync(RouteOptimizationRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ServiceAreaResult> GetServiceAreaAsync(ServiceAreaRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ClosestFacilityResult> FindClosestFacilityAsync(ClosestFacilityRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
