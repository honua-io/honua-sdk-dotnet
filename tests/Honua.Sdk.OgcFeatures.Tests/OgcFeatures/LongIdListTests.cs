// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Web;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class LongIdListTests
{
    [Theory]
    [InlineData(null, null, 0, 5000)]
    [InlineData(1500, 700, 700, 1500)]
    [InlineData(null, 5000, 5000, 0)]
    public async Task LongIdList_IsReadInPartsThatFitTheAddress(int? limit, int? offset, int skipped, int rowCount)
    {
        var requests = new List<Uri>();
        var query = Query(5000) with { Limit = limit, Offset = offset };
        await WithSelectingServerAsync(requests, async client =>
        {
            var expected = query.Ids!.Skip(skipped).Take(rowCount).Select(id => $"{id}").ToArray();
            Assert.Equal(expected, (await client.QueryAsync(query)).Features.Select(feature => feature.Id));
            Assert.Equal(
                expected,
                (await client.QueryPagesAsync(query).ToArrayAsync()).SelectMany(page => page.Features).Select(feature => feature.Id));
        });

        Assert.All(requests, request => Assert.InRange(request.AbsoluteUri.Length, 1, 8000));
        Assert.All(requests, request => Assert.Equal("a=1", HttpUtility.ParseQueryString(request.Query)["filter"]));
        Assert.All(requests, request => Assert.Null(HttpUtility.ParseQueryString(request.Query)["offset"]));
    }

    [Fact]
    public async Task LongIdListWhoseLastRowsAreGone_ReportsNothingMore()
    {
        var query = Query(5000);
        await WithSelectingServerAsync(
            [],
            async client =>
            {
                var result = await client.QueryAsync(query);
                var pages = await client.QueryPagesAsync(query).ToArrayAsync();

                Assert.Equal(10, result.Features.Count);
                Assert.False(result.HasMoreResults);
                Assert.False(Assert.Single(pages).HasMoreResults);
            },
            lastExistingId: query.Ids![9]);
    }

    [Fact]
    public async Task ShortIds_StayWithinTheCountThatTheServerAccepts()
    {
        var requests = new List<Uri>();
        await WithSelectingServerAsync(requests, async client =>
            Assert.Equal(1500, (await client.QueryAsync(Query(1500) with { Ids = [.. Enumerable.Range(0, 1500).Select(id => (long)id)] })).Features.Count));

        Assert.True(requests.Count > 1);
        Assert.All(requests, request => Assert.InRange(IdsOf(request).Length, 1, 1000));
    }

    [Fact]
    public async Task ShortIdList_IsSentOnceWithTheCallersPaging()
    {
        var requests = new List<Uri>();
        var query = Query(20) with { Limit = 5, Offset = 2, OrderBy = "name" };
        await WithSelectingServerAsync(requests, client => client.QueryAsync(query));

        var sent = HttpUtility.ParseQueryString(Assert.Single(requests).Query);
        Assert.Equal(("5", "2", "name"), (sent["limit"], sent["offset"], sent["sortby"]));
    }

    [Fact]
    public async Task LongIdListWithOrderBy_IsRefused()
        => await WithSelectingServerAsync([], client =>
            Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(Query(5000) with { OrderBy = "name" })));

    [Fact]
    public async Task AddressTooLong_SaysWhatToDo()
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestUriTooLong)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };

        var error = await Assert.ThrowsAsync<HonuaHttpException>(
            () => new HonuaOgcFeaturesClient(http).QueryAsync(Query(1) with { Filter = new string('x', 9000) }));

        Assert.Equal(414, error.HttpStatus);
        Assert.Contains("address is too long for the server", error.Message, StringComparison.Ordinal);
    }

    private static FeatureQueryRequest Query(int idCount) => new()
    {
        Source = new FeatureSource { CollectionId = "parks" },
        Filter = "a=1",
        Ids = [.. Enumerable.Range(1_000_000, idCount).Select(id => (long)id)],
    };

    private static string[] IdsOf(Uri request) => HttpUtility.ParseQueryString(request.Query)["ids"]!.Split(',');

    private static async Task WithSelectingServerAsync(
        List<Uri> requests, Func<HonuaOgcFeaturesClient, Task> read, long lastExistingId = long.MaxValue)
    {
        using var handler = new MockHttpHandler(request =>
        {
            requests.Add(request.RequestUri!);
            var existing = IdsOf(request.RequestUri!).Where(id => long.Parse(id, CultureInfo.InvariantCulture) <= lastExistingId);
            var features = string.Join(',', existing.Select(id => $$"""{"id":{{id}},"type":"Feature"}"""));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"type":"FeatureCollection","features":[{{features}}]}""", Encoding.UTF8, "application/geo+json"),
            });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        await read(new HonuaOgcFeaturesClient(http));
    }
}
