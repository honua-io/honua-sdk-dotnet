// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Web;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class ObjectIdBatchTests
{
    [Fact]
    public async Task BatchesAboveTheRowLimit_StillReturnEveryFeatureOnce()
    {
        IHonuaFeatureServerClient client = LayerThatReturnsAtMost(rowLimit: 500, rowCount: 1200);

        var read = await client.QueryAllFeaturesByObjectIdBatchesAsync("parks", 0, new FeatureServerQueryParams())
            .SelectMany(page => page.Features!).Select(feature => feature.Attributes!["OBJECTID"].GetInt64()).ToListAsync();

        Assert.Equal(Enumerable.Range(1, 1200).Select(id => (long)id), read);
    }

    [Fact]
    public async Task BatchThatNeverReturnsARow_Throws()
    {
        IHonuaFeatureServerClient client = LayerThatReturnsAtMost(rowLimit: 0, rowCount: 3);

        var failure = await Assert.ThrowsAsync<HonuaFeatureServerException>(
            () => client.QueryAllFeaturesByObjectIdBatchesAsync("parks", 0, new FeatureServerQueryParams()).ToListAsync().AsTask());

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData(2, 2)]
    public async Task QueryIds_ReadsEveryPageUnlessTheCallerLimitsIt(int? resultRecordCount, int expected)
    {
        var client = TestHelpers.CreateFeatureServerClient(request =>
        {
            var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var ids = Enumerable.Range(1, 5).Skip(int.Parse(query["resultOffset"] ?? "0")).Take(2).ToArray();
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                $$"""{"objectIds":[{{string.Join(",", ids)}}],"exceededTransferLimit":{{(ids[^1] < 5 ? "true" : "false")}}}"""));
        });

        var ids = await client.QueryIdsAsync("parks", 0, new FeatureServerQueryParams { ResultRecordCount = resultRecordCount });

        Assert.Equal(Enumerable.Range(1, expected).Select(id => (long)id), ids);
    }

    private static HonuaFeatureServerClient LayerThatReturnsAtMost(int rowLimit, int rowCount) => TestHelpers.CreateFeatureServerClient(async request =>
    {
        var query = HttpUtility.ParseQueryString(request.Content is null ? request.RequestUri!.Query : await request.Content.ReadAsStringAsync());
        if (query["returnIdsOnly"] == "true")
        {
            return TestHelpers.CreateRawJsonResponse($$"""{"objectIds":[{{string.Join(",", Enumerable.Range(1, rowCount))}}]}""");
        }

        var requested = query["objectIds"]!.Split(',');
        var features = requested.Take(rowLimit).Select(id => $$$"""{"attributes":{"OBJECTID":{{{id}}}}}""");
        return TestHelpers.CreateRawJsonResponse(
            $$"""{"objectIdFieldName":"OBJECTID","features":[{{string.Join(",", features)}}],"exceededTransferLimit":{{(requested.Length > rowLimit ? "true" : "false")}}}""");
    });
}
