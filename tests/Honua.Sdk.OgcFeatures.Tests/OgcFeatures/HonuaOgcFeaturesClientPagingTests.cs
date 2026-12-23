// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class HonuaOgcFeaturesClientPagingTests
{
    [Fact]
    public async Task GetItemsPagesAsync_ResolvesEachLinkAgainstItsPage()
    {
        var paths = new List<string>();
        var client = TestHelpers.CreateOgcFeaturesClient(request =>
        {
            paths.Add(request.RequestUri!.PathAndQuery);
            var links = paths.Count switch
            {
                1 => """[{ "href": "?offset=10", "rel": "next" }]""",
                2 => """[{ "href": "cursor/items", "rel": "next" }]""",
                3 => """[{ "href": "?offset=10", "rel": "next" }]""",
                _ => "[]",
            };

            return Task.FromResult(TestHelpers.CreateRawJsonResponse($$"""
                {
                    "type": "FeatureCollection",
                    "features": [{ "type": "Feature", "id": "{{paths.Count}}", "properties": {} }],
                    "links": {{links}}
                }
                """));
        });

        var pages = new List<OgcFeatureCollection>();
        await foreach (var page in client.GetItemsPagesAsync("roads"))
        {
            pages.Add(page);
        }

        Assert.Equal(4, pages.Count);
        Assert.Equal([
            "/ogc/features/collections/roads/items?f=json",
            "/ogc/features/collections/roads/items?offset=10",
            "/ogc/features/collections/roads/cursor/items",
            "/ogc/features/collections/roads/cursor/items?offset=10"
        ], paths);
    }

    [Fact]
    public Task GetItemsPagesAsync_NextLinkReturnsToAVisitedPage_Throws()
        => ExpectedFailure.WaitingOnAsync("#741", "No exception was thrown", async () =>
        {
            var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse("""
                {
                    "type": "FeatureCollection",
                    "features": [{ "type": "Feature", "id": "1", "properties": {} }],
                    "links": [{ "href": "?offset=10", "rel": "next" }]
                }
                """)));

            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await foreach (var _ in client.GetItemsPagesAsync("roads").Take(10))
                {
                }
            });
        });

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
                {"type":"FeatureCollection","features":[],"links":[{"href":"?offset=10","rel":"next"}]}
                """));
        })) { BaseAddress = new Uri("http://localhost:5000") };
        var client = new HonuaOgcFeaturesClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in client.GetItemsPagesAsync("roads", cancellationToken: cancellation.Token))
            {
            }
        });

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
            var response = TestHelpers.CreateRawJsonResponse("""
                {"type":"FeatureCollection","features":[],"links":[{"href":"?offset=10","rel":"next"}]}
                """);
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
            Assert.NotNull(page.Features);
            Assert.Empty(page.Features);
            pageCount++;
        }

        Assert.Equal(1, pageCount);
        Assert.Equal(["/ogc/features/collections/roads/items?f=json", "/canonical/items?offset=10"], paths);
    }
}
