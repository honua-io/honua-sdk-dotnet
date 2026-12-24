// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Web;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class UnmarkedPageCapTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(4)]
    public async Task CappedPagesWithoutTheTransferLimitMark_ReadsEveryRowOnce(int? pageSize)
    {
        var offsets = new List<int>();
        var client = CreateSilentlyCappingClient(total: 7, cap: 3, offsets);

        var pages = await client.QueryPagesAsync(
            "svc", 0, new FeatureServerQueryParams { ResultRecordCount = pageSize }).ToListAsync();

        Assert.Equal(Enumerable.Range(0, 7), pages.SelectMany(page => page.Features!).Select(feature => feature.Attributes!["ID"].GetInt32()));
        Assert.Equal([3, 3, 1], pages.Select(page => page.Features!.Count));
        Assert.Equal([0, 3, 6, 7], offsets);
    }

    [Theory]
    [InlineData(2, new[] { 0 })]
    [InlineData(3, new[] { 0 })]
    [InlineData(5, new[] { 0, 3 })]
    public async Task CappedPagesWithoutTheTransferLimitMark_StopAtTheCallersLimit(int limit, int[] expectedOffsets)
    {
        var offsets = new List<int>();
        var client = CreateSilentlyCappingClient(total: 7, cap: 3, offsets);

        var pages = await client.QueryPagesAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Limit = limit,
        }).ToListAsync();

        Assert.Equal(limit, pages.Sum(page => page.Features.Count));
        Assert.Equal(expectedOffsets, offsets);
    }

    [Theory]
    [InlineData("""{ "objectIdFieldName": "ID", "features": [{ "attributes": { "ID": 1 } }] }""")]
    [InlineData("""{ "features": [{ "attributes": { "NAME": "a" }, "geometry": { "x": 1, "y": 2 } }] }""")]
    public async Task UnmarkedPageIsServedAgain_ThrowsInsteadOfReadingOn(string page)
    {
        var callCount = 0;
        var client = TestHelpers.CreateFeatureServerClient(_ =>
        {
            callCount++;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(page));
        });

        var failure = await Assert.ThrowsAsync<HonuaFeatureServerException>(
            async () => await client.QueryPagesAsync("svc", 0, new FeatureServerQueryParams()).ToListAsync());

        Assert.Contains(nameof(FeatureServerQueryParams.MaxPages), failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, callCount);
        Assert.Single(await client.QueryPagesAsync("svc", 0, new FeatureServerQueryParams { MaxPages = 1 }).ToListAsync());
    }

    [Theory]
    [InlineData(new long[] { 1, 2, 2 }, new[] { 0 })]
    [InlineData(new long[] { 1, 2, 9 }, new[] { 0, 2 })]
    public async Task ObjectIdSelection_ReadsOnOnlyWhileARowIsMissing(long[] objectIds, int[] expectedOffsets)
    {
        var offsets = new List<int>();
        var client = CreateSilentlyCappingClient(total: 2, cap: 3, offsets);

        var pages = await client.QueryPagesAsync("svc", 0, new FeatureServerQueryParams { ObjectIds = objectIds }).ToListAsync();

        Assert.Equal(2, Assert.Single(pages).Features!.Count);
        Assert.Equal(expectedOffsets, offsets);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task EmptyPageAfterTheLastRow_LeavesNoMoreResultsToReport(string marksTheLastRow)
    {
        var client = TestHelpers.CreatePagedFeatureServerClient(
            $$"""{ "objectIdFieldName": "ID", "features": [{ "attributes": { "ID": 1 } }], "exceededTransferLimit": {{marksTheLastRow}} }""");

        var pages = await client.QueryPagesAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
        }).ToListAsync();

        Assert.Equal("1", Assert.Single(pages.SelectMany(page => page.Features)).Id);
        Assert.False(pages[^1].HasMoreResults);
    }

    [Fact]
    public async Task AnswersThatIgnoreTheOffset_AreAskedForOnce()
    {
        FeatureServerQueryParams[] queries =
        [
            new() { ReturnIdsOnly = true },
            new() { ReturnCountOnly = true },
            new() { ReturnExtentOnly = true },
            new() { OutStatistics = "[]" },
        ];
        var callCount = 0;
        var client = TestHelpers.CreateFeatureServerClient(_ =>
        {
            callCount++;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                """{ "objectIds": [1], "count": 1, "features": [{ "attributes": { "TOTAL": 1 } }] }"""));
        });

        foreach (var query in queries)
        {
            Assert.Single(await client.QueryPagesAsync("svc", 0, query).ToListAsync());
        }

        Assert.Equal(queries.Length, callCount);
    }

    private static HonuaFeatureServerClient CreateSilentlyCappingClient(int total, int cap, List<int> offsets)
        => TestHelpers.CreateFeatureServerClient(request =>
        {
            var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var offset = int.Parse(query["resultOffset"] ?? "0", CultureInfo.InvariantCulture);
            var asked = int.Parse(query["resultRecordCount"] ?? $"{total}", CultureInfo.InvariantCulture);
            offsets.Add(offset);
            var features = Enumerable.Range(offset, Math.Min(Math.Min(asked, cap), total - offset))
                .Select(id => $$"""{ "attributes": { "ID": {{id}} } }""");
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                $$"""{ "objectIdFieldName": "ID", "features": [{{string.Join(",", features)}}] }"""));
        });
}
