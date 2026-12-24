// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public partial class HonuaGrpcClientTests
{
    [Fact]
    public async Task QueryPagesAsync_OnlyTheFirstPageNamesTheCrs_StatesItOnEveryPage()
    {
        var first = CreatePage([1], isLastPage: false);
        first.SpatialReference = new Proto.SpatialReference { Wkid = 26904 };
        var client = CreateStreamingClient([first, CreatePage([2], isLastPage: true)], []);

        var pages = await ReadPagesAsync(
            client, new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "svc", LayerId = 0 } });

        Assert.Equal(["EPSG:26904", "EPSG:26904"], pages.Select(page => page.Crs));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task QueryFeaturesStreamAsync_ClosesWithoutLastPage_Throws(int pageCount)
    {
        var pages = Enumerable.Range(1, pageCount).Select(id => CreatePage([id], isLastPage: false));
        var client = CreateStreamingClient(pages, []);

        var request = new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 };
        var error = await Assert.ThrowsAsync<HonuaGrpcException>(
            async () => await client.QueryFeaturesStreamAsync(request).CountAsync());

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.True(error.Retryable);
    }

    [Theory]
    [InlineData(3, null, null)]
    [InlineData(3, 7, null)]
    [InlineData(7, 7, null)]
    [InlineData(10, 7, 8L)]
    [InlineData(null, 7, 8L)]
    public async Task QueryPagesAsync_StreamsUpToTheTotalLimit(int? pageSize, int? limit, long? sentLimit)
    {
        var requests = new List<Proto.QueryFeaturesRequest>();
        var client = CreateStreamingClient(
            [CreatePage([1, 2, 3, 4, 5], isLastPage: false), CreatePage([6, 7, 8, 9], isLastPage: true)], requests);

        var pages = await ReadPagesAsync(client, new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            PageSize = pageSize,
            Limit = limit,
        });

        Assert.Equal(limit ?? 9, pages.Sum(page => page.Features.Count));
        Assert.All(pages, page => Assert.InRange(page.Features.Count, 1, pageSize ?? 9));
        Assert.Equal(limit.HasValue, pages[^1].HasMoreResults);
        Assert.Equal(sentLimit ?? 0, Assert.Single(requests).ResultRecordCountLong);
    }

    [Theory]
    [InlineData(1999, 2000L)]
    [InlineData(2000, null)]
    [InlineData(5000, null)]
    public async Task QueryPagesAsync_LimitAtTheServerMaximum_IsCountedByTheClient(int limit, long? sentLimit)
    {
        var requests = new List<Proto.QueryFeaturesRequest>();
        var client = CreateStreamingClient([CreatePage(Enumerable.Range(1, 6000), isLastPage: true)], requests);

        var pages = await ReadPagesAsync(client, FirstRows(limit));

        Assert.Equal(limit, pages.Sum(page => page.Features.Count));
        Assert.True(pages[^1].HasMoreResults);
        Assert.Equal(sentLimit ?? 0, Assert.Single(requests).ResultRecordCountLong);
    }

    [Theory]
    [InlineData(5000, 5000, true)]
    [InlineData(6000, 6000, false)]
    [InlineData(7000, 6000, false)]
    public async Task QueryAsync_LimitAboveTheServerMaximum_CollectsTheStream(int limit, int expectedRows, bool hasMore)
    {
        var requests = new List<Proto.QueryFeaturesRequest>();
        var lastPage = CreatePage(Enumerable.Range(2001, 4000), isLastPage: true);
        lastPage.ObjectIdFieldName = string.Empty;
        var client = CreateStreamingClient([CreatePage(Enumerable.Range(1, 2000), isLastPage: false), lastPage], requests);

        var result = await client.QueryAsync(FirstRows(limit) with { Offset = 10, OrderBy = "OBJECTID" });

        Assert.Equal(Enumerable.Range(1, expectedRows).Select(id => $"{id}"), result.Features.Select(feature => feature.Id));
        Assert.Equal(expectedRows, result.NumberReturned);
        Assert.Equal(hasMore, result.HasMoreResults);
        Assert.Equal("OBJECTID", result.ObjectIdFieldName);
        var request = Assert.Single(requests);
        Assert.Equal(10, request.ResultOffsetLong);
        Assert.Equal(0, request.ResultRecordCountLong);
    }

    [Fact]
    public async Task QueryAsync_IdsOnlyLimitAboveTheServerMaximum_IsCountedByTheClient()
    {
        long? sentLimit = null;
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client.Setup(c => c.QueryFeaturesAsync(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) =>
            {
                sentLimit = request.ResultRecordCountLong;
                var response = new Proto.QueryFeaturesResponse();
                response.ObjectIds.AddRange(Enumerable.Range(1, 6000).Select(id => (long)id));
                return CreateAsyncUnaryCall(response);
            });

        var result = await new HonuaGrpcClient(client.Object).QueryAsync(FirstRows(5000) with { ReturnIdsOnly = true });

        Assert.Equal(0, sentLimit);
        Assert.Equal(5000, result.ObjectIds.Count);
        Assert.True(result.HasMoreResults);
    }

    [Fact]
    public async Task QueryPagesAsync_MaxPages_ReportsMore()
    {
        var client = CreateStreamingClient([CreatePage([1], isLastPage: false), CreatePage([2], isLastPage: true)], []);

        var pages = await ReadPagesAsync(client, new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            MaxPages = 1,
        });

        Assert.True(Assert.Single(pages).HasMoreResults);
    }

    [Fact]
    public async Task QueryPagesAsync_IdsOnly_LimitIsTheTotalAcrossPages()
    {
        var pageSizes = new List<long>();
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client.Setup(c => c.QueryFeaturesAsync(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) =>
            {
                pageSizes.Add(request.ResultRecordCountLong);
                var response = new Proto.QueryFeaturesResponse { ExceededTransferLimit = true };
                response.ObjectIds.AddRange(Enumerable.Range((int)request.ResultOffsetLong, (int)request.ResultRecordCountLong).Select(id => (long)id));
                return CreateAsyncUnaryCall(response);
            });

        var pages = await ReadPagesAsync(new HonuaGrpcClient(client.Object), new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            ReturnIdsOnly = true,
            PageSize = 2,
            Limit = 5,
        });

        Assert.Equal([0L, 1L, 2L, 3L, 4L], pages.SelectMany(page => page.ObjectIds));
        Assert.Equal([2L, 2L, 2L], pageSizes);
    }

    private static FeatureQueryRequest FirstRows(int limit)
        => new() { Source = new FeatureSource { ServiceId = "svc", LayerId = 0 }, Limit = limit };

    private static Proto.FeaturePage CreatePage(IEnumerable<int> ids, bool isLastPage)
    {
        var page = new Proto.FeaturePage { ObjectIdFieldName = "OBJECTID", IsLastPage = isLastPage };
        page.Features.AddRange(ids.Select(id => new Proto.Feature { Id = id }));
        return page;
    }

    private static HonuaGrpcClient CreateStreamingClient(
        IEnumerable<Proto.FeaturePage> pages, ICollection<Proto.QueryFeaturesRequest> requests)
    {
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client.Setup(c => c.QueryFeaturesStream(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) => requests.Add(request))
            .Returns(CreateAsyncServerStreamingCall(pages));
        return new HonuaGrpcClient(client.Object);
    }

    private static async Task<List<FeatureQueryResult>> ReadPagesAsync(HonuaGrpcClient client, FeatureQueryRequest request)
    {
        var pages = new List<FeatureQueryResult>();
        await foreach (var page in client.QueryPagesAsync(request))
        {
            pages.Add(page);
        }

        return pages;
    }

    [Fact]
    public async Task QueryPagesAsync_PageSizeAndMaxPages_LimitTheRowsThatAreReturned()
    {
        var client = CreateStreamingClient([CreatePage(Enumerable.Range(1, 1000), isLastPage: true)], []);

        var pages = await ReadPagesAsync(client, new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            PageSize = 10,
            MaxPages = 2,
        });

        Assert.Equal([10, 10], pages.Select(page => page.Features.Count));
        Assert.Equal([10, 10], pages.Select(page => page.NumberReturned));
        Assert.True(pages[^1].HasMoreResults);
    }
}
