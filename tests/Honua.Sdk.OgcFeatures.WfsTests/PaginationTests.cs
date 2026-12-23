// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class PaginationTests
{
    [Fact]
    public async Task AutoPage_MultiplePages_YieldsAllFeatures()
    {
        var page1 = """
            {
                "type": "FeatureCollection",
                "numberMatched": 3,
                "numberReturned": 2,
                "features": [
                    { "type": "Feature", "id": "1", "geometry": null, "properties": { "name": "a" } },
                    { "type": "Feature", "id": "2", "geometry": null, "properties": { "name": "b" } }
                ]
            }
            """;

        var page2 = """
            {
                "type": "FeatureCollection",
                "numberMatched": 3,
                "numberReturned": 1,
                "features": [
                    { "type": "Feature", "id": "3", "geometry": null, "properties": { "name": "c" } }
                ]
            }
            """;

        var callCount = 0;
        var client = TestHelpers.CreateClient(req =>
        {
            callCount++;
            var query = req.RequestUri!.Query;

            if (query.Contains("STARTINDEX=0") || !query.Contains("STARTINDEX"))
            {
                return Task.FromResult(TestHelpers.CreateGeoJsonResponse(page1));
            }

            Assert.Contains("STARTINDEX=2", query);
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(page2));
        });

        var features = new List<WfsFeature>();
        await foreach (var feature in client.GetFeaturesAsyncEnumerable(
            new GetFeaturesRequest { TypeNames = "parcels", StartIndex = 0 }))
        {
            features.Add(feature);
        }

        Assert.Equal(3, features.Count);
        Assert.Equal("1", features[0].Id);
        Assert.Equal("2", features[1].Id);
        Assert.Equal("3", features[2].Id);
    }

    [Fact]
    public async Task AutoPage_EmptyFirstPage_YieldsNothing()
    {
        var emptyPage = """
            {
                "type": "FeatureCollection",
                "numberMatched": 0,
                "numberReturned": 0,
                "features": []
            }
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(emptyPage)));

        var features = new List<WfsFeature>();
        await foreach (var feature in client.GetFeaturesAsyncEnumerable(
            new GetFeaturesRequest { TypeNames = "parcels" }))
        {
            features.Add(feature);
        }

        Assert.Empty(features);
    }

    [Fact]
    public async Task AutoPage_NumberMatchedUnknown_StopsOnEmptyPage()
    {
        var page1 = """
            {
                "type": "FeatureCollection",
                "numberMatched": "unknown",
                "numberReturned": 1,
                "features": [
                    { "type": "Feature", "id": "1", "geometry": null, "properties": {} }
                ]
            }
            """;

        var page2 = """
            {
                "type": "FeatureCollection",
                "numberMatched": "unknown",
                "numberReturned": 0,
                "features": []
            }
            """;

        var requestIndex = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            var json = requestIndex++ == 0 ? page1 : page2;
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(json));
        });

        var features = new List<WfsFeature>();
        await foreach (var feature in client.GetFeaturesAsyncEnumerable(
            new GetFeaturesRequest { TypeNames = "parcels", StartIndex = 0 }))
        {
            features.Add(feature);
        }

        Assert.Single(features);
    }

    [Fact]
    public async Task AutoPage_ServerReportsZeroReturnedButHasFeatures_AdvancesByActualCount()
    {
        // Adversarial/buggy server: numberReturned=0 on page 1 even though the body carries
        // features. The pager must advance by the ACTUAL feature count (2), request STARTINDEX=2,
        // and not break prematurely on the bogus numberReturned=0.
        var page1 = """
            {
                "type": "FeatureCollection",
                "numberMatched": 3,
                "numberReturned": 0,
                "features": [
                    { "type": "Feature", "id": "1", "geometry": null, "properties": {} },
                    { "type": "Feature", "id": "2", "geometry": null, "properties": {} }
                ]
            }
            """;

        var page2 = """
            {
                "type": "FeatureCollection",
                "numberMatched": 3,
                "numberReturned": 99,
                "features": [
                    { "type": "Feature", "id": "3", "geometry": null, "properties": {} }
                ]
            }
            """;

        var observedStartIndexes = new List<string>();
        var callCount = 0;
        var client = TestHelpers.CreateClient(req =>
        {
            callCount++;
            observedStartIndexes.Add(req.RequestUri!.Query);
            var query = req.RequestUri!.Query;
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(
                query.Contains("STARTINDEX=2") ? page2 : page1));
        });

        var features = new List<WfsFeature>();
        await foreach (var feature in client.GetFeaturesAsyncEnumerable(
            new GetFeaturesRequest { TypeNames = "parcels", StartIndex = 0 }))
        {
            features.Add(feature);
        }

        // All 3 features delivered; advancement used the actual count (2), so STARTINDEX=2 fetched
        // page 2, and over-advancing by numberReturned=99 did not skip records.
        Assert.Equal(3, features.Count);
        Assert.Equal(["1", "2", "3"], features.Select(f => f.Id));
        Assert.Contains(observedStartIndexes, q => q.Contains("STARTINDEX=2"));
    }

    [Fact]
    public void HasMoreResults_AllReturned_ReturnsFalse()
    {
        var collection = new WfsFeatureCollection
        {
            NumberMatched = 5,
            NumberReturned = 5,
            Features = Enumerable.Range(1, 5)
                .Select(i => new WfsFeature { Id = i.ToString() })
                .ToList(),
        };

        Assert.False(collection.HasMoreResults);
    }

    [Fact]
    public void HasMoreResults_PartialReturn_ReturnsTrue()
    {
        var collection = new WfsFeatureCollection
        {
            NumberMatched = 100,
            NumberReturned = 10,
        };

        Assert.True(collection.HasMoreResults);
    }

    [Fact]
    public void HasMoreResults_UnknownTotal_ReturnsTrue()
    {
        var collection = new WfsFeatureCollection
        {
            NumberMatched = null,
            NumberReturned = 10,
        };

        Assert.True(collection.HasMoreResults);
    }

    [Fact]
    public void HasMoreResults_EmptyPage_ReturnsFalse()
    {
        var collection = new WfsFeatureCollection
        {
            NumberMatched = 100,
            NumberReturned = 0,
        };

        Assert.False(collection.HasMoreResults);
    }

    [Fact]
    public async Task AutoPage_Cancellation_StopsIteration()
    {
        var pageJson = """
            {
                "type": "FeatureCollection",
                "numberMatched": 1000,
                "numberReturned": 1,
                "features": [
                    { "type": "Feature", "id": "1", "geometry": null, "properties": {} }
                ]
            }
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(pageJson)));

        using var cts = new CancellationTokenSource();
        var count = 0;

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var feature in client.GetFeaturesAsyncEnumerable(
                new GetFeaturesRequest { TypeNames = "parcels", StartIndex = 0 }, cts.Token))
            {
                count++;
                if (count >= 2)
                {
                    cts.Cancel();
                }
            }
        });

        Assert.True(count >= 1);
    }

    [Fact]
    public async Task GetFeaturesAsyncEnumerable_ReadsEveryPageOfALongResult()
    {
        const int total = 150;
        var requests = 0;
        var client = CreatePagingClient(total, () => requests++);

        var ids = new List<string?>();
        await foreach (var feature in client.GetFeaturesAsyncEnumerable(new GetFeaturesRequest { TypeNames = "parcels", Count = 1 }))
        {
            ids.Add(feature.Id);
        }

        Assert.Equal(Enumerable.Range(0, total).Select(index => $"{index}"), ids);
        Assert.Equal(total, requests);
    }

    [Fact]
    public async Task QueryPagesAsync_ReadsEveryPageAndReportsMoreUntilTheLast()
    {
        const int total = 150;
        var client = CreatePagingClient(total);

        var pages = await ReadPagesAsync(client.QueryPagesAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            PageSize = 1,
        }));

        Assert.Equal(total, pages.Sum(page => page.Features.Count));
        Assert.All(pages.SkipLast(1), page => Assert.True(page.HasMoreResults));
        Assert.False(pages[^1].HasMoreResults);
    }

    [Fact]
    public async Task QueryPagesAsync_LimitIsTheTotalAcrossPages()
    {
        var client = CreatePagingClient(total: 20);

        var pages = await ReadPagesAsync(client.QueryPagesAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            PageSize = 3,
            Limit = 7,
        }));

        Assert.Equal([3, 3, 1], pages.Select(page => page.Features.Count));
        Assert.True(pages[^1].HasMoreResults);
    }

    [Fact]
    public async Task GetFeaturePagesAsync_StopsAtMaxPagesAndReportsMore()
    {
        var requests = 0;
        var client = CreatePagingClient(total: 5, () => requests++);

        var pages = await ReadPagesAsync(client.GetFeaturePagesAsync(
            new GetFeaturesRequest { TypeNames = "parcels", Count = 2, MaxPages = 2 }));

        Assert.Equal(4, pages.Sum(page => page.Features.Count));
        Assert.True(pages[^1].HasMoreResults);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task GetFeaturePagesAsync_CompletesWhenMaxPagesIsExactlyEnough()
    {
        var client = CreatePagingClient(total: 4);

        var pages = await ReadPagesAsync(client.GetFeaturePagesAsync(
            new GetFeaturesRequest { TypeNames = "parcels", Count = 2, MaxPages = 2 }));

        Assert.Equal(4, pages.Sum(page => page.Features.Count));
        Assert.False(pages[^1].HasMoreResults);
    }

    [Fact]
    public void GetFeaturesAsyncEnumerable_WithMaxPages_IsRejected()
    {
        var client = CreatePagingClient(total: 1);

        Assert.Throws<ArgumentException>(() => client.GetFeaturesAsyncEnumerable(
            new GetFeaturesRequest { TypeNames = "parcels", MaxPages = 1 }));
    }

    [Fact]
    public async Task GetFeaturesAsyncEnumerable_KeepsTwoIdenticalPagesInARow()
    {
        var requests = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            requests++;
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse("""
                {
                    "type": "FeatureCollection", "numberMatched": 2, "numberReturned": 1,
                    "features": [{ "type": "Feature", "geometry": null, "properties": { "name": "same" } }]
                }
                """));
        });

        var count = 0;
        await foreach (var _ in client.GetFeaturesAsyncEnumerable(new GetFeaturesRequest { TypeNames = "parcels" }))
        {
            count++;
        }

        Assert.Equal(2, count);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task GetFeaturesAsyncEnumerable_EmptyPageBeforeTheReportedTotal_Throws()
    {
        var requests = 0;
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateGeoJsonResponse(requests++ == 0
            ? """{ "type": "FeatureCollection", "numberMatched": 3, "features": [{ "type": "Feature", "id": "1", "properties": {} }] }"""
            : """{ "type": "FeatureCollection", "numberMatched": 3, "features": [] }""")));

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in client.GetFeaturesAsyncEnumerable(new GetFeaturesRequest { TypeNames = "parcels" }))
            {
            }
        });
    }

    [Theory]
    [InlineData(1, "\"unknown\"")]
    [InlineData(2, "\"unknown\"")]
    [InlineData(1, "2")]
    public async Task GetFeaturesAsyncEnumerable_IgnoredStartIndex_Throws(int distinctPageCount, string numberMatched)
    {
        var requests = 0;
        var client = TestHelpers.CreateClient(_ =>
        {
            var id = requests++ % distinctPageCount;
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(
                $$"""{ "type": "FeatureCollection", "numberMatched": {{numberMatched}}, "features": [{ "type": "Feature", "id": "{{id}}", "properties": {} }] }"""));
        });

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in client.GetFeaturesAsyncEnumerable(new GetFeaturesRequest { TypeNames = "parcels" }))
            {
            }
        });

        Assert.Equal(distinctPageCount + 1, requests);
    }

    private static HonuaWfsClient CreatePagingClient(int total, Action? onRequest = null)
        => TestHelpers.CreateClient(request =>
        {
            onRequest?.Invoke();
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
            var start = int.Parse(query["STARTINDEX"] ?? "0", CultureInfo.InvariantCulture);
            var count = Math.Min(int.Parse(query["COUNT"]!, CultureInfo.InvariantCulture), total - start);
            var features = string.Join(",", Enumerable.Range(start, count)
                .Select(index => $$"""{ "type": "Feature", "id": "{{index}}", "geometry": null, "properties": {} }"""));
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(
                $$"""{ "type": "FeatureCollection", "numberMatched": {{total}}, "numberReturned": {{count}}, "features": [{{features}}] }"""));
        });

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
