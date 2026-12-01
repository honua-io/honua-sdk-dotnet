// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class HonuaFeatureServerClientH3Tests
{
    private const string SampleFeatureServerH3Response = """
        {
          "features": [
            {
              "attributes": {
                "cellIndex": "86283082fffffff",
                "count": 19,
                "total_value": 1250.5
              },
              "geometry": {
                "rings": [[[-157.86, 21.31], [-157.85, 21.31], [-157.85, 21.32], [-157.86, 21.31]]],
                "spatialReference": { "wkid": 4326 }
              }
            }
          ]
        }
        """;

    [Fact]
    public async Task QueryH3Async_SendsGetWithExpectedParametersAndParsesFeatures()
    {
        HttpMethod? method = null;
        string? pathAndQuery = null;
        var client = TestHelpers.CreateFeatureServerClient(req =>
        {
            method = req.Method;
            pathAndQuery = req.RequestUri!.PathAndQuery;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(SampleFeatureServerH3Response));
        });

        const string stats = """[{"statisticType":"sum","onStatisticField":"val","outStatisticFieldName":"total_value"}]""";
        var response = await client.QueryH3Async(
            "parcels",
            0,
            new FeatureServerH3Params
            {
                Resolution = 6,
                Where = "status = 'open'",
                KRingDistance = 2,
                OutStatistics = stats,
                Token = "abc"
            });

        Assert.Equal(HttpMethod.Get, method);
        Assert.NotNull(pathAndQuery);
        Assert.StartsWith("/rest/services/parcels/FeatureServer/0/queryH3?", pathAndQuery, StringComparison.Ordinal);
        Assert.Contains("f=json", pathAndQuery, StringComparison.Ordinal);
        Assert.Contains("resolution=6", pathAndQuery, StringComparison.Ordinal);
        Assert.Contains("kRingDistance=2", pathAndQuery, StringComparison.Ordinal);
        Assert.Contains("where=status", pathAndQuery, StringComparison.Ordinal);
        Assert.Contains("outStatistics=", pathAndQuery, StringComparison.Ordinal);
        Assert.Contains("token=abc", pathAndQuery, StringComparison.Ordinal);

        Assert.NotNull(response.Features);
        Assert.Single(response.Features);
        Assert.Equal("86283082fffffff", response.Features[0].Attributes!["cellIndex"].GetString());
        Assert.Equal(19, response.Features[0].Attributes!["count"].GetInt32());
        Assert.NotNull(response.Features[0].Geometry);
    }

    [Fact]
    public async Task QueryH3Async_FallsBackToPostFormWhenUrlExceedsThreshold()
    {
        HttpMethod? method = null;
        string? path = null;
        string? formBody = null;
        var client = TestHelpers.CreateFeatureServerClient(async req =>
        {
            method = req.Method;
            path = req.RequestUri!.AbsolutePath;
            formBody = req.Content is null ? null : await req.Content.ReadAsStringAsync();
            return TestHelpers.CreateRawJsonResponse(SampleFeatureServerH3Response);
        });

        var longWhere = "id IN (" + string.Join(",", Enumerable.Range(1, 600)) + ")";
        _ = await client.QueryH3Async(
            "parcels",
            1,
            new FeatureServerH3Params { Resolution = 8, Where = longWhere });

        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/rest/services/parcels/FeatureServer/1/queryH3", path);
        Assert.NotNull(formBody);
        Assert.Contains("resolution=8", formBody, StringComparison.Ordinal);
        Assert.Contains("f=json", formBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(16, null)]
    [InlineData(7, -1)]
    [InlineData(7, 21)]
    public async Task QueryH3Async_RejectsInvalidResolutionOrKRingDistance(int resolution, int? kRing)
    {
        var client = TestHelpers.CreateFeatureServerClient(_ =>
            Task.FromResult(TestHelpers.CreateRawJsonResponse(SampleFeatureServerH3Response)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.QueryH3Async("parcels", 0, new FeatureServerH3Params { Resolution = resolution, KRingDistance = kRing }));
    }

    [Fact]
    public async Task QueryH3Async_AcceptsBoundaryValuesAndOmitsNullOptionals()
    {
        string? pathAndQuery = null;
        var client = TestHelpers.CreateFeatureServerClient(req =>
        {
            pathAndQuery = req.RequestUri!.PathAndQuery;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(SampleFeatureServerH3Response));
        });

        _ = await client.QueryH3Async("parcels", 0, new FeatureServerH3Params { Resolution = 0, KRingDistance = 20 });

        Assert.Equal("/rest/services/parcels/FeatureServer/0/queryH3?f=json&resolution=0&kRingDistance=20", pathAndQuery);
    }

    [Fact]
    public async Task QueryH3Async_ThrowsOnGeoServicesErrorEnvelope()
    {
        var client = TestHelpers.CreateFeatureServerClient(_ =>
            Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"error":{"code":503,"message":"h3-pg not installed"}}""")));

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(() =>
            client.QueryH3Async("parcels", 0, new FeatureServerH3Params { Resolution = 15 }));
        Assert.Contains("h3-pg", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InterfaceDefaultImplementation_ThrowsNotSupportedException()
    {
        IHonuaFeatureServerClient stub = new MinimalFeatureServerClient();
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            stub.QueryH3Async("parcels", 0, new FeatureServerH3Params { Resolution = 5 }));
    }

    private sealed class MinimalFeatureServerClient : IHonuaFeatureServerClient
    {
        public Task<FeatureServerServiceInfo> GetServiceInfoAsync(string serviceId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FeatureServerLayerInfo> GetLayerInfoAsync(string serviceId, int layerId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FeatureServerQueryResponse> QueryAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<long> QueryCountAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<long>> QueryIdsAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FeatureServerExtent> QueryExtentAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public IAsyncEnumerable<FeatureServerQueryResponse> QueryPagesAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FeatureServerQueryResponse> QueryStatisticsAsync(string serviceId, int layerId, FeatureServerStatisticsParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<FeatureServerValidateSqlResponse> ValidateSqlAsync(string serviceId, int layerId, string where, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<HttpResponseMessage> QueryRawAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
