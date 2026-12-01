// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Exceptions;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class HonuaOgcFeaturesClientH3Tests
{
    private const string SampleH3Response = """
        {
          "type": "FeatureCollection",
          "numberReturned": 1,
          "features": [
            {
              "type": "Feature",
              "geometry": {
                "type": "Polygon",
                "coordinates": [[[-157.86, 21.31], [-157.85, 21.31], [-157.85, 21.32], [-157.86, 21.31]]]
              },
              "properties": {
                "cellIndex": "872830828ffffff",
                "count": 42
              }
            }
          ]
        }
        """;

    [Fact]
    public async Task QueryH3Async_SendsGetWithResolutionAndParsesGeoJsonCells()
    {
        HttpRequestMessage? captured = null;
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            captured = req;
            return Task.FromResult(CreateResponse(HttpStatusCode.OK, SampleH3Response, "application/geo+json"));
        });

        var result = await client.QueryH3Async("parcels", 7);

        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Get, captured.Method);
        Assert.Equal("/ogc/features/collections/parcels/h3?resolution=7", captured.RequestUri!.PathAndQuery);
        Assert.Equal(1, result.NumberReturned);
        Assert.NotNull(result.Features);
        var feature = Assert.Single(result.Features);
        Assert.NotNull(feature.Properties);
        Assert.Equal("872830828ffffff", feature.Properties["cellIndex"].GetString());
        Assert.Equal(42, feature.Properties["count"].GetInt32());
        Assert.NotNull(feature.Geometry);
        Assert.Equal("Polygon", feature.Geometry!.Value.GetProperty("type").GetString());
    }

    [Fact]
    public async Task QueryH3Async_EscapesCollectionIdAndIncludesOptionalToken()
    {
        string? pathAndQuery = null;
        var client = TestHelpers.CreateOgcFeaturesClient(req =>
        {
            pathAndQuery = req.RequestUri!.PathAndQuery;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(SampleH3Response));
        });

        _ = await client.QueryH3Async(
            "city parcels",
            new OgcH3Params { Resolution = 0, Token = "tok+1" });

        Assert.Equal("/ogc/features/collections/city%20parcels/h3?resolution=0&token=tok%2B1", pathAndQuery);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(16)]
    public async Task QueryH3Async_RejectsOutOfRangeResolution(int resolution)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ =>
            Task.FromResult(TestHelpers.CreateRawJsonResponse(SampleH3Response)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.QueryH3Async("parcels", resolution));
    }

    [Fact]
    public async Task QueryH3Async_RejectsNullArguments()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ =>
            Task.FromResult(TestHelpers.CreateRawJsonResponse(SampleH3Response)));

        await Assert.ThrowsAsync<ArgumentNullException>(() => client.QueryH3Async(null!, 5));
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.QueryH3Async("parcels", null!));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotImplemented)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task QueryH3Async_PropagatesServerErrorsWithReceipt(HttpStatusCode statusCode)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ =>
            Task.FromResult(CreateResponse(statusCode, """{"title":"H3 unavailable","status":503}""", "application/problem+json")));

        var ex = await Assert.ThrowsAsync<HonuaOgcFeaturesException>(() => client.QueryH3Async("parcels", 15));
        Assert.Equal(statusCode, ex.StatusCode);
        Assert.NotNull(ex.FailureReceipt);
    }

    private static HttpResponseMessage CreateResponse(HttpStatusCode statusCode, string body, string mediaType)
        => new(statusCode) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    [Fact]
    public async Task InterfaceDefaultImplementation_ThrowsNotSupportedException()
    {
        IHonuaOgcFeaturesClient stub = new MinimalOgcClient();

        await Assert.ThrowsAsync<NotSupportedException>(() => stub.QueryH3Async("parcels", 5));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.QueryH3Async("parcels", new OgcH3Params { Resolution = 5 }));
    }

    private sealed class MinimalOgcClient : IHonuaOgcFeaturesClient
    {
        public Task<OgcLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<OgcConformance> GetConformanceAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<OgcCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<OgcCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<OgcQueryables> GetQueryablesAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<OgcFeatureCollection> GetItemsAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<OgcFeature> GetItemAsync(string collectionId, string featureId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public IAsyncEnumerable<OgcFeatureCollection> GetItemsPagesAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<HttpResponseMessage> GetItemsRawAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
