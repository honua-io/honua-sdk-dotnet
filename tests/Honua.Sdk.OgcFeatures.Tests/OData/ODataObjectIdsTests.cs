// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class ODataObjectIdsTests
{
    private static readonly long[] LongList = Enumerable.Range(1, 2500).Select(id => (long)id).ToArray();

    [Theory]
    [InlineData(null, new long[] { 7, 9, 7 }, "ObjectId in (7,9)")]
    [InlineData("a eq 1 or b eq 2", new long[] { 7 }, "(a eq 1 or b eq 2) and ObjectId in (7)")]
    [InlineData("a eq 1", new long[0], "(a eq 1) and ObjectId lt 0 and ObjectId gt 0")]
    public async Task ObjectIds_AreAddedToTheFilterOfEveryRead(string? filter, long[] ids, string sentFilter)
    {
        var query = new ODataQueryOptions { Filter = filter, ObjectIds = ids };
        var sent = new List<string>();

        await ReadAsync(client => client.QueryEntitiesAsync("Features", query), sent);
        await ReadAsync(client => client.QueryPagesAsync("Features", query).CountAsync().AsTask(), sent);
        await ReadAsync(client => client.GetDeltaAsync("Features", query), sent);
        await ReadAsync(client => client.GetCountAsync("Features", query), sent);

        Assert.Equal(4, sent.Count);
        Assert.All(sent, request => Assert.Contains($"$filter={Uri.EscapeDataString(sentFilter)}", request, StringComparison.Ordinal));
    }

    [Fact]
    public async Task LongList_IsReadInPartsThatTheServerAccepts()
    {
        var query = new ODataQueryOptions { ObjectIds = LongList };
        var sent = new List<string>();

        var pages = await ReadAsync(client => client.QueryPagesAsync("Features", query).ToListAsync().AsTask(), sent);

        Assert.Equal([true, true, false], pages.Select(page => page.HasMoreResults));
        Assert.Equal([1000, 1000, 500], sent.Select(request => request.Split("%2C").Length));
        sent.Clear();
        Assert.Equal(12, await ReadAsync(client => client.GetCountAsync("Features", query), sent));
        Assert.Equal(3, sent.Count);
    }

    [Fact]
    public async Task LongList_StopsAtThePageLimit()
    {
        var query = new ODataQueryOptions { ObjectIds = LongList };
        var sent = new List<string>();
        const string Unfinished = """{"value":[{"ObjectId":1}],"@odata.nextLink":"https://honua.test/odata/Features?$skiptoken=1"}""";

        var page = await ReadAsync(
            client => client.QueryPagesAsync("Features", query).SingleAsync().AsTask(), sent, Unfinished);

        Assert.True(page.HasMoreResults);
        Assert.Single(sent);
    }

    [Fact]
    public async Task LongList_InAReadThatNeedsOneAnswer_IsRefused()
    {
        var query = new ODataQueryOptions { ObjectIds = LongList };
        ODataQueryOptions[] refused =
        [
            query with { OrderBy = ["name"] }, query with { Top = 5 }, query with { Skip = 5 }, query with { Count = true },
            query with { Apply = "aggregate($count as n)" }, query with { SkipToken = "1" }, query with { TrackChanges = true },
        ];
        foreach (var options in refused)
        {
            await AssertRefusedAsync(client => client.QueryPagesAsync("Features", options).CountAsync().AsTask());
        }

        await AssertRefusedAsync(client => client.QueryEntitiesAsync("Features", query));
        await AssertRefusedAsync(client => client.GetDeltaAsync("Features", query));

        static async Task AssertRefusedAsync<T>(Func<HonuaODataClient, Task<T>> read)
        {
            var sent = new List<string>();
            await Assert.ThrowsAsync<NotSupportedException>(() => ReadAsync(read, sent));
            Assert.Empty(sent);
        }
    }

    private static async Task<T> ReadAsync<T>(Func<HonuaODataClient, Task<T>> read, List<string> sent, string page = """{"value":[]}""")
    {
        using var handler = new MockHttpHandler(async request =>
        {
            var isCount = request.RequestUri!.AbsolutePath.EndsWith("/$count", StringComparison.Ordinal);
            sent.Add(request.Content is null ? request.RequestUri.AbsoluteUri : await request.Content.ReadAsStringAsync());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(isCount ? "4" : page, Encoding.UTF8, "application/json"),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        return await read(new HonuaODataClient(http, new HonuaODataClientOptions { MaxAutoPages = 1 }));
    }
}
