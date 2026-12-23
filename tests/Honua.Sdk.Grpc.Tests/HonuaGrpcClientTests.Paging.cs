// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public partial class HonuaGrpcClientTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task QueryFeaturesStreamAsync_ClosesWithoutLastPage_Throws(int pageCount)
    {
        var pages = Enumerable.Range(1, pageCount).Select(id => CreatePage([id], isLastPage: false));
        var client = CreateStreamingClient(pages, []);

        var error = await Assert.ThrowsAsync<HonuaGrpcException>(async () =>
        {
            await foreach (var _ in client.QueryFeaturesStreamAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 }))
            {
            }
        });

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.True(error.Retryable);
    }

    [Theory]
    [InlineData(3, null, null)]
    [InlineData(3, 7, null)]
    [InlineData(10, 7, 7L)]
    [InlineData(null, 7, 7L)]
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
        Assert.Equal(limit.HasValue, pages[^1].HasMoreResults);
        Assert.Equal(sentLimit ?? 0, Assert.Single(requests).ResultRecordCountLong);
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
}
