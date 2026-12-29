// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class HonuaOgcFeaturesClientPagingTests
{
    [Fact]
    public async Task GetItemsPagesAsync_ResolvesEachLinkAgainstItsPageAndThrowsOnResolvedCycle()
    {
        var paths = new List<string>();
        var client = TestHelpers.CreateOgcFeaturesClient(request =>
        {
            paths.Add(request.RequestUri!.PathAndQuery);
            var next = paths.Count switch
            {
                1 => "?offset=10",
                2 => "cursor/items",
                3 => "?offset=10",
                4 => "http://localhost:5000/ogc/features/collections/roads/items?f=json",
                _ => throw new InvalidOperationException("The initial page was requested twice."),
            };

            return Task.FromResult(TestHelpers.CreateRawJsonResponse($$"""
                {
                    "type": "FeatureCollection",
                    "features": [{ "type": "Feature", "id": "{{paths.Count}}", "properties": {} }],
                    "links": [{ "href": "{{next}}", "rel": "next" }]
                }
                """));
        });

        var pages = new List<OgcFeatureCollection>();
        await Assert.ThrowsAsync<HonuaHttpException>(async () =>
        {
            await foreach (var page in client.GetItemsPagesAsync("roads"))
            {
                pages.Add(page);
            }
        });

        Assert.Equal(4, pages.Count);
        Assert.Equal([
            "/ogc/features/collections/roads/items?f=json",
            "/ogc/features/collections/roads/items?offset=10",
            "/ogc/features/collections/roads/cursor/items",
            "/ogc/features/collections/roads/cursor/items?offset=10"
        ], paths);
    }

    [Fact]
    public async Task GetItemsPagesAsync_CancelledDuringAPageFetch_CancelsTheRequest()
    {
        using var cancellation = new CancellationTokenSource();
        var requests = 0;
        var requestWasCancelled = false;
        using var http = new HttpClient(new MockHttpHandler((_, requestToken) =>
        {
            if (++requests == 2)
            {
                cancellation.Cancel();
                requestWasCancelled = requestToken.IsCancellationRequested;
                requestToken.ThrowIfCancellationRequested();
            }

            return Task.FromResult(TestHelpers.CreateRawJsonResponse("""
                {"type":"FeatureCollection","features":[{"type":"Feature","id":"1","properties":{}}],"links":[{"href":"?offset=10","rel":"next"}]}
                """));
        }))
        { BaseAddress = new Uri("http://localhost:5000") };
        var client = new HonuaOgcFeaturesClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await client.GetItemsPagesAsync("roads", cancellationToken: cancellation.Token).CountAsync());

        Assert.Equal(2, requests);
        Assert.True(requestWasCancelled);
    }

    [Fact]
    public async Task GetItemsPagesAsync_UsesEffectiveUriAfterRedirect()
    {
        var paths = new List<string>();
        var client = TestHelpers.CreateOgcFeaturesClient(request =>
        {
            paths.Add(request.RequestUri!.PathAndQuery);
            var links = paths.Count == 1 ? """[{"href":"?offset=10","rel":"next"}]""" : "[]";
            var response = TestHelpers.CreateRawJsonResponse(
                $$$"""{"type":"FeatureCollection","features":[{"type":"Feature","id":"{{{paths.Count}}}","properties":{}}],"links":{{{links}}}}""");
            if (paths.Count == 1)
            {
                request.RequestUri = new Uri("http://localhost:5000/canonical/items?f=json");
                response.RequestMessage = request;
            }

            return Task.FromResult(response);
        });

        var pageCount = 0;
        await foreach (var page in client.GetItemsPagesAsync("roads"))
        {
            Assert.Equal($"{++pageCount}", Assert.Single(page.Features!).Id!.Value.GetString());
        }

        Assert.Equal(2, pageCount);
        Assert.Equal(["/ogc/features/collections/roads/items?f=json", "/canonical/items?offset=10"], paths);
    }

    [Fact]
    public async Task GetItemsPagesAsync_LinkBackToARedirectedPage_ThrowsWithoutReadingItAgain()
    {
        var requests = 0;
        var client = TestHelpers.CreateOgcFeaturesClient(request =>
        {
            requests++;
            var response = TestHelpers.CreateRawJsonResponse(
                """{"type":"FeatureCollection","features":[{"type":"Feature","properties":{}}],"links":[{"href":"/canonical/items?f=json","rel":"next"}]}""");
            request.RequestUri = new Uri("http://localhost:5000/canonical/items?f=json");
            response.RequestMessage = request;
            return Task.FromResult(response);
        });

        await Assert.ThrowsAsync<HonuaHttpException>(() => ReadPagesAsync(client.GetItemsPagesAsync("roads")));

        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task GetItemsPagesAsync_PageRedirectedToAnEarlierPage_ThrowsWithoutReturningItAgain()
    {
        var client = TestHelpers.CreateOgcFeaturesClient(request =>
        {
            var response = TestHelpers.CreateRawJsonResponse(
                """{"type":"FeatureCollection","numberMatched":2,"features":[{"type":"Feature","properties":{}}],"links":[{"href":"/items?offset=1","rel":"next"}]}""");
            request.RequestUri = new Uri("http://localhost:5000/canonical/items");
            response.RequestMessage = request;
            return Task.FromResult(response);
        });
        var pageCount = 0;

        await Assert.ThrowsAsync<HonuaHttpException>(async () =>
        {
            await foreach (var _ in client.GetItemsPagesAsync("roads"))
            {
                pageCount++;
            }
        });

        Assert.Equal(1, pageCount);
    }

    [Fact]
    public async Task QueryPagesAsync_ReadsEveryPageOfALongResult()
    {
        const int total = 150;
        var client = CreatePagingClient(total);

        var pages = await ReadPagesAsync(client.QueryPagesAsync(CreateQuery(pageSize: 1)));

        Assert.Equal(Enumerable.Range(0, total).Select(index => $"{index}"), pages.SelectMany(page => page.Features).Select(feature => feature.Id));
        Assert.False(pages[^1].HasMoreResults);
    }

    [Fact]
    public async Task QueryPagesAsync_LimitIsTheTotalAcrossPages()
    {
        var client = CreatePagingClient(total: 20);

        var pages = await ReadPagesAsync(client.QueryPagesAsync(CreateQuery(pageSize: 3) with { Limit = 7 }));

        Assert.Equal([3, 3, 1], pages.Select(page => page.Features.Count));
        Assert.True(pages[^1].HasMoreResults);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(4, false)]
    public async Task GetItemsPagesAsync_MaxPages_KeepsTheNextLinkOnlyWhenMoreRemain(int total, bool hasNextLink)
    {
        var client = CreatePagingClient(total);

        var pages = await ReadPagesAsync(client.GetItemsPagesAsync("roads", new OgcItemsParams { Limit = 2, MaxPages = 2 }));

        Assert.Equal(2, pages.Count);
        Assert.Equal(hasNextLink, pages[^1].Links!.Any(link => link.Rel == "next"));
    }

    [Fact]
    public async Task GetItemsPagesAsync_KeepsTwoIdenticalPagesInARow()
    {
        var requests = 0;
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            CreatePageJson("""{"type":"Feature","properties":{"name":"same"}}""", ++requests < 2 ? "?offset=1" : null))));

        var pages = await ReadPagesAsync(client.GetItemsPagesAsync("roads"));

        Assert.Equal(2, pages.Sum(page => page.Features!.Count));
    }

    [Fact]
    public async Task GetItemsPagesAsync_EmptyPageWithNextLink_Throws()
    {
        var requests = 0;
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            CreatePageJson(++requests == 1 ? """{"type":"Feature","id":"1","properties":{}}""" : "", $"?offset={requests}"))));

        await Assert.ThrowsAsync<HonuaHttpException>(() => ReadPagesAsync(client.GetItemsPagesAsync("roads")));

        Assert.Equal(2, requests);
    }

    private static FeatureQueryRequest CreateQuery(int pageSize)
        => new() { Source = new FeatureSource { CollectionId = "roads" }, PageSize = pageSize };

    private static HonuaOgcFeaturesClient CreatePagingClient(int total)
        => TestHelpers.CreateOgcFeaturesClient(request =>
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var offset = int.Parse(query["offset"] ?? "0", CultureInfo.InvariantCulture);
            var limit = int.Parse(query["limit"]!, CultureInfo.InvariantCulture);
            var features = Enumerable.Range(offset, Math.Min(limit, total - offset))
                .Select(index => $$$"""{"type":"Feature","id":"{{{index}}}","properties":{}}""");
            var next = offset + limit < total ? $"?limit={limit}&offset={offset + limit}" : null;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(CreatePageJson(string.Join(",", features), next)));
        });

    private static string CreatePageJson(string features, string? next)
    {
        var links = next is null ? "" : $$"""{"href":"{{next}}","rel":"next"}""";
        return $$"""{"type":"FeatureCollection","features":[{{features}}],"links":[{{links}}]}""";
    }

    private static async Task<List<TPage>> ReadPagesAsync<TPage>(IAsyncEnumerable<TPage> source)
    {
        var pages = new List<TPage>();
        await foreach (var page in source)
        {
            pages.Add(page);
        }

        return pages;
    }
}
