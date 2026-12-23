// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed partial class HonuaODataPagingTests
{
    [Fact]
    public async Task QueryPagesAsync_MoreThanOneHundredPages_ReturnsEveryRow()
    {
        using var server = new PagedEntitySet(rowCount: 150, pageSize: 1);

        var pages = await ReadAsync(server);

        Assert.Equal(Enumerable.Range(0, 150), Ids(pages));
        Assert.False(pages[^1].HasMoreResults);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(12, false)]
    [InlineData(20, false)]
    [InlineData(int.MaxValue, false)]
    public async Task QueryPagesAsync_Top_ReportsWhetherRowsRemain(int top, bool hasMore)
    {
        using var server = new PagedEntitySet(rowCount: 12, pageSize: 5);

        var pages = await ReadAsync(server, new ODataQueryOptions { Top = top });

        Assert.Equal(Enumerable.Range(0, Math.Min(top, 12)), Ids(pages));
        Assert.Equal(hasMore, pages[^1].HasMoreResults);
        Assert.All(pages, page => Assert.NotEmpty(page.Entities));
        Assert.Null(pages[^1].NextLink);
    }

    [Fact]
    public async Task QueryPagesAsync_TrackChanges_SendsTheRequestedTopAndKeepsTheDeltaLink()
    {
        var requests = new List<(string Query, bool TracksChanges)>();
        using var handler = new MockHttpHandler(request =>
        {
            requests.Add((request.RequestUri!.Query, request.Headers.Contains("Prefer")));
            return Task.FromResult(Json(requests.Count == 1
                ? """{"value":[{"id":0}],"@odata.nextLink":"Features?$skiptoken=1"}"""
                : """{"value":[{"id":1}],"@odata.deltaLink":"Features?$deltatoken=1"}"""));
        });

        var pages = await ReadAsync(handler, new ODataQueryOptions { Top = 2, TrackChanges = true });

        Assert.Equal([("?$top=2", true), ("?$skiptoken=1", false)], requests);
        Assert.NotNull(pages[^1].DeltaLink);
    }

    [Fact]
    public async Task QueryPagesAsync_MaxAutoPages_StopsAndReportsMore()
    {
        using var server = new PagedEntitySet(rowCount: 12, pageSize: 5);

        var pages = await ReadAsync(server, options: new HonuaODataClientOptions { MaxAutoPages = 2 });

        Assert.Equal(Enumerable.Range(0, 10), Ids(pages));
        Assert.True(pages[^1].HasMoreResults);
        Assert.NotNull(pages[^1].NextLink);
        Assert.Equal(2, server.RequestCount);
    }

    [Fact]
    public async Task QueryPagesAsync_EmptyPageWithNextLink_ContinuesToTheNextPage()
    {
        var bodies = new Queue<string>(
        [
            """{"value":[],"@odata.nextLink":"Features?$skiptoken=1"}""",
            """{"value":[{"id":0}]}""",
        ]);
        using var handler = new MockHttpHandler(_ => Task.FromResult(Json(bodies.Dequeue())));

        Assert.Equal([0], Ids(await ReadAsync(handler)));
    }

    [Fact]
    public async Task QueryPagesAsync_NextLinkRepeats_Throws()
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(Json(
            """{"value":[{"id":1}],"@odata.nextLink":"Features?$skiptoken=p2"}""")));

        await Assert.ThrowsAsync<HonuaHttpException>(() => ReadAsync(handler));
    }

    [Theory]
    [InlineData("Features")]
    [InlineData("/odata/Features")]
    [InlineData("https://honua.test/odata/Features")]
    public async Task QueryPagesAsync_NextLinkToTheFirstPage_ThrowsAfterOneRequest(string nextLink)
    {
        var requestCount = 0;
        using var handler = new MockHttpHandler(_ =>
        {
            requestCount++;
            return Task.FromResult(Json($$"""{"value":[{"id":1}],"@odata.nextLink":"{{nextLink}}"}"""));
        });

        await Assert.ThrowsAsync<HonuaHttpException>(() => ReadAsync(handler, new ODataQueryOptions { TrackChanges = true }));
        Assert.Equal(1, requestCount);
    }

    [Fact]
    public async Task QueryPagesAsync_NegativeTop_Throws()
    {
        using var server = new PagedEntitySet(rowCount: 1, pageSize: 1);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ReadAsync(server, new ODataQueryOptions { Top = -1 }));
    }

    private static IEnumerable<int> Ids(IEnumerable<ODataEntityPage> pages)
        => pages.SelectMany(page => page.Entities).Select(entity => entity.GetProperty("id").GetInt32());

    private static async Task<List<ODataEntityPage>> ReadAsync(
        HttpMessageHandler handler, ODataQueryOptions? query = null, HonuaODataClientOptions? options = null)
    {
        using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://honua.test") };
        var pages = new List<ODataEntityPage>();
        await foreach (var page in new HonuaODataClient(http, options).QueryPagesAsync("Features", query))
        {
            pages.Add(page);
        }

        return pages;
    }

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>Serves rows numbered from zero; a next link carries the part of $top that is still to be read.</summary>
    private sealed partial class PagedEntitySet(int rowCount, int pageSize) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            var query = request.RequestUri!.Query;
            var skip = Read(SkipPattern(), query) ?? 0;
            var top = Read(TopPattern(), query) ?? int.MaxValue;
            var rows = Math.Min(Math.Min(top, pageSize), rowCount - skip);
            var value = string.Join(',', Enumerable.Range(skip, rows).Select(id => $$"""{"id":{{id}}}"""));
            var next = skip + rows < rowCount && rows < top
                ? $",\"@odata.nextLink\":\"Features?$skip={skip + rows}{(top == int.MaxValue ? "" : $"&$top={top - rows}")}\""
                : "";
            return Task.FromResult(Json($$"""{"value":[{{value}}]{{next}}}"""));
        }

        private static int? Read(Regex pattern, string query)
            => pattern.Match(query) is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;

        [GeneratedRegex(@"\$skip=(\d+)")]
        private static partial Regex SkipPattern();

        [GeneratedRegex(@"\$top=(\d+)")]
        private static partial Regex TopPattern();
    }
}
