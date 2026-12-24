// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class SourceQueryContractTests
{
    [Theory]
    [InlineData("features")]
    [InlineData("ids")]
    public async Task QueryAll_RespectsServerCapOffsetAndTotalLimit(string mode)
    {
        var paging = ReadContract().GetProperty("paging");
        var ids = paging.GetProperty("ids").EnumerateArray().Select(item => item.GetInt64()).ToArray();
        var cap = paging.GetProperty("serverCap").GetInt32();

        foreach (var scenario in paging.GetProperty("cases").EnumerateArray())
        {
            var query = new SourceQuery
            {
                Offset = scenario.GetProperty("offset").GetInt32(),
                Limit = scenario.GetProperty("limit").Deserialize<int?>(),
                ReturnIdsOnly = mode == "ids"
            };

            var calls = 0;
            var source = CreateSource(request =>
            {
                calls++;
                var parameters = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
                var idsOnly = parameters["returnIdsOnly"] == "true";
                Assert.Equal(mode == "ids" && query.Offset == 0 && query.Limit is null, idsOnly);
                var offset = int.Parse(parameters["resultOffset"] ?? "0", System.Globalization.CultureInfo.InvariantCulture);
                return Page(ids, (offset, cap), idsOnly ? "ids" : "features");
            });
            var result = await source.QueryAllAsync(query);

            var expected = scenario.GetProperty("expectedIds").EnumerateArray().Select(id => id.GetInt64()).ToArray();
            AssertPage(mode, result, expected);
            var pagesWithRows = (expected.Length + cap - 1) / cap;
            var onlyAnEmptyPageEndsTheRead = !(expected.Length >= query.Limit) && !(mode == "ids" && query.Offset == 0 && query.Limit is null);
            Assert.Equal(query.Limit == 0 ? 0 : Math.Max(1, pagesWithRows + (onlyAnEmptyPageEndsTheRead ? 1 : 0)), calls);
            Assert.Equal(query.Limit != 0 && query.Offset + expected.Length < ids.Length, result.HasMoreResults);
        }
    }

    [Theory]
    [InlineData("ids")]
    [InlineData("features")]
    public async Task SourcePages_EnforceOneBudgetAndKeepContinuationMetadata(string mode)
    {
        var offsets = new List<int>();
        var source = CreateSource(request =>
        {
            var parameters = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var offset = int.Parse(parameters["resultOffset"]!, System.Globalization.CultureInfo.InvariantCulture);
            offsets.Add(offset);
            return Page([4, 5, 6, 7, 8], (offset, 2), "features");
        });
        var query = new SourceQuery { Offset = 1, Limit = 3, ReturnIdsOnly = mode == "ids" };
        var pages = new List<FeatureQueryResult>();
        await foreach (var page in source.QueryPagesAsync(query))
        {
            pages.Add(page);
        }

        Assert.Equal([1, 3], offsets);
        Assert.Equal(2, pages.Count);
        AssertPage(mode, pages[0], [5, 6]);
        AssertPage(mode, pages[1], [7]);
        Assert.True(pages[1].HasMoreResults);
        var single = await source.QueryAsync(query with { Limit = 1 });
        AssertPage(mode, single, [5]);
        Assert.True(single.HasMoreResults);
    }

    [Fact]
    public async Task SourcePages_ZeroLimitAvoidsRequestsAndHonorsCancellation()
    {
        var source = CreateSource(_ => throw new InvalidOperationException("Unexpected request"));
        var query = new SourceQuery { Limit = 0 };
        Assert.Empty((await source.QueryAsync(query)).Features);
        await using var pages = source.QueryPagesAsync(query).GetAsyncEnumerator();
        Assert.False(await pages.MoveNextAsync());
        await using var canceled = source.QueryPagesAsync(query, new CancellationToken(true)).GetAsyncEnumerator();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await canceled.MoveNextAsync(); });
    }

    [Fact]
    public async Task QueryObjectIds_FollowsFeaturePagesWithoutRestartingTheOffset()
    {
        var offsets = new List<int>();
        var source = CreateSource(request =>
        {
            var parameters = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
            Assert.Null(parameters["returnIdsOnly"]);
            Assert.Equal("false", parameters["returnGeometry"]);
            Assert.Equal("*", parameters["outFields"]);
            Assert.Equal("OBJECTID ASC", parameters["orderByFields"]);
            var offset = int.Parse(parameters["resultOffset"]!, System.Globalization.CultureInfo.InvariantCulture);
            offsets.Add(offset);
            return Page([4, 5, 6, 7, 8, 9], (offset, 2), "features");
        });

        var ids = await source.QueryObjectIdsAsync(new SourceQuery
        {
            Offset = 1,
            Limit = 3,
            Fields = ["name"],
            OrderBy = "OBJECTID ASC"
        });

        Assert.Equal(["5", "6", "7"], ids);
        Assert.Equal([1, 3], offsets);
    }

    [Fact]
    public async Task Query_OrderedObjectIdsUseFeatureRowsWithoutReturningAttributes()
    {
        var source = CreateSource(request =>
        {
            var parameters = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
            Assert.Null(parameters["returnIdsOnly"]);
            Assert.Equal("OBJECTID DESC", parameters["orderByFields"]);
            return Page([5, 4, 3], (0, 2), "features");
        });

        var page = await source.QueryAsync(new SourceQuery { ReturnIdsOnly = true, OrderBy = "OBJECTID DESC" });

        AssertPage("ids", page, [5, 4]);
        Assert.True(page.HasMoreResults);
    }

    [Fact]
    public async Task QueryObjectIds_RefusesRowsMissingObjectIds()
    {
        var source = CreateSource(_ => """{"objectIdFieldName":"id","features":[{"attributes":{}}]}""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => source.QueryObjectIdsAsync(new SourceQuery { Limit = 1 }));
    }

    [Fact]
    public async Task QueryAll_RetainsExtentAndZeroCount()
    {
        var extent = ReadContract().GetProperty("extent");
        var source = CreateSource(request => request.RequestUri!.Query.Contains("returnExtentOnly=true", StringComparison.Ordinal)
            ? JsonSerializer.Serialize(new { extent, count = 3 })
            : """{"count":0}""");

        var bounds = await source.QueryAllAsync(new SourceQuery { ReturnExtentOnly = true });
        var count = await source.QueryAllAsync(new SourceQuery { ReturnCountOnly = true });

        Assert.NotNull(bounds.Extent);
        Assert.Equal(extent.GetProperty("xmin").GetDouble(), bounds.Extent.MinX);
        Assert.Equal(extent.GetProperty("ymin").GetDouble(), bounds.Extent.MinY);
        Assert.Equal(extent.GetProperty("xmax").GetDouble(), bounds.Extent.MaxX);
        Assert.Equal(extent.GetProperty("ymax").GetDouble(), bounds.Extent.MaxY);
        Assert.Equal(3, bounds.NumberMatched);
        Assert.Equal(bounds.Extent, bounds.Project(SourceResultContext.Default.String).Extent);
        Assert.Equal(0, count.NumberMatched);
        Assert.Null(count.Extent);
    }

    private static void AssertPage(string mode, FeatureQueryResult result, long[] expected)
    {
        if (mode == "ids")
        {
            Assert.Empty(result.Features);
            Assert.Equal(expected, result.ObjectIds);
            Assert.Equal(expected, result.Project(SourceResultContext.Default.String).ObjectIds);
        }
        else
        {
            Assert.Empty(result.ObjectIds);
            Assert.Equal(expected.Length, result.NumberReturned);
            Assert.Equal(expected, result.Features.Select(row => row.Attributes["OBJECTID"].GetInt64()));
        }

        if (expected.Length > 0)
        {
            Assert.Equal("OBJECTID", result.ObjectIdFieldName);
        }
    }

    private static string Page(long[] ids, (int Offset, int Cap) window, string mode)
    {
        var rows = ids.Skip(window.Offset).Take(window.Cap).ToArray();
        return JsonSerializer.Serialize(new
        {
            objectIdFieldName = "OBJECTID",
            exceededTransferLimit = window.Offset + rows.Length < ids.Length,
            objectIds = mode == "ids" ? rows : null,
            features = mode == "features" ? rows.Select(id => new { attributes = new { OBJECTID = id } }) : null
        });
    }

    private static IHonuaSource CreateSource(Func<HttpRequestMessage, string> respond)
    {
        var client = TestHelpers.CreateFeatureServerClient(request =>
            Task.FromResult(TestHelpers.CreateRawJsonResponse(respond(request))));
        return new HonuaSource(new SourceDescriptor
        {
            Id = "parks/0",
            Protocol = FeatureProtocolIds.GeoServicesFeatureService,
            Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 }
        }, client);
    }

    private static JsonElement ReadContract()
    {
        var path = Path.Join(AppContext.BaseDirectory, "Fixtures", "sdk-contract", "behavior.v1.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        return json.RootElement.Clone();
    }
}

[JsonSerializable(typeof(string))]
internal sealed partial class SourceResultContext : JsonSerializerContext;
