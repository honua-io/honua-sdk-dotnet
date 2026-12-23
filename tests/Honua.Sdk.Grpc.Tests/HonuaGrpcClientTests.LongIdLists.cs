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
    [InlineData(null, null, 1, 5000, 3)]
    [InlineData(10, null, 1, 10, 1)]
    [InlineData(2500, 10, 11, 2500, 2)]
    [InlineData(null, 4500, 4501, 500, 3)]
    public async Task LongIdList_IsReadInPartsThatTheServerAccepts(
        int? limit, int? offset, int firstId, int rowCount, int requestCount)
    {
        var requests = new List<Proto.QueryFeaturesRequest>();
        var client = CreateSelectingClient(requests);
        var query = LongQuery() with { Limit = limit, Offset = offset };

        var result = await client.QueryAsync(query);
        var sent = requests.ToArray();
        var pages = await ReadPagesAsync(client, query);

        string[] expected = [.. Enumerable.Range(firstId, rowCount).Select(id => $"{id}")];
        Assert.Equal(expected, result.Features.Select(feature => feature.Id));
        Assert.Equal(expected, pages.SelectMany(page => page.Features).Select(feature => feature.Id));
        Assert.Equal(limit is not null, result.HasMoreResults);
        Assert.Equal(requestCount, sent.Length);
        Assert.All(sent, request => Assert.InRange(request.ObjectIds.Count, 1, 2000));
        Assert.All(sent, request => Assert.Equal(0, request.ResultOffsetLong));
    }

    [Fact]
    public async Task LongFeatureIdListWithRepeats_ReadsEveryRowOnce()
    {
        var requests = new List<Proto.QueryFeaturesRequest>();
        var client = CreateSelectingClient(requests);
        string[] ids = [.. Enumerable.Range(1, 1500).Select(id => $"{id}")];

        var result = await client.QueryAsync(LongQuery() with { Ids = null, FeatureIds = [.. ids, .. ids] });

        Assert.Equal(ids, result.Features.Select(feature => feature.Id));
        Assert.Single(requests);
    }

    [Fact]
    public async Task LongIdList_CountIdsAndExtentCoverEveryPart()
    {
        var client = CreateSelectingClient([]);

        Assert.Equal(5000, (await client.QueryAsync(LongQuery() with { ReturnCountOnly = true })).NumberMatched);
        Assert.Equal(
            Enumerable.Range(1, 5000).Select(id => (long)id),
            (await client.QueryAsync(LongQuery() with { ReturnIdsOnly = true })).ObjectIds);
        var extent = (await client.QueryAsync(LongQuery() with { ReturnExtentOnly = true })).Extent;
        Assert.Equal((1d, -5000d, 5000d, -1d), (extent!.MinX, extent.MinY, extent.MaxX, extent.MaxY));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1000)]
    [InlineData(2000)]
    public async Task LongIdListWhoseLastRowsAreGone_ReportsNothingMore(int lastExistingId)
    {
        var client = CreateSelectingClient([], lastExistingId);

        var result = await client.QueryAsync(LongQuery());
        var pages = await ReadPagesAsync(client, LongQuery());

        Assert.Equal(lastExistingId, result.Features.Count);
        Assert.False(result.HasMoreResults);
        Assert.False(Assert.Single(pages).HasMoreResults);
    }

    [Fact]
    public async Task LongIdList_EveryPageButTheLastReportsMore()
        => Assert.Equal([true, true, false], (await ReadPagesAsync(CreateSelectingClient([]), LongQuery())).Select(page => page.HasMoreResults));

    [Fact]
    public async Task LongIdList_CountOfDistinctValues_IsRefused()
        => await Assert.ThrowsAsync<NotSupportedException>(() => CreateSelectingClient([]).QueryAsync(
            LongQuery() with { ReturnCountOnly = true, ReturnDistinct = true, Fields = ["kind"] }));

    [Theory]
    [InlineData("name", false)]
    [InlineData(null, true)]
    public async Task LongIdList_OrderOrDistinctAcrossParts_IsRefused(string? orderBy, bool isDistinct)
    {
        var client = CreateSelectingClient([]);
        var query = LongQuery() with { OrderBy = orderBy, ReturnDistinct = isDistinct };

        await Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(query));
        await Assert.ThrowsAsync<NotSupportedException>(() => ReadPagesAsync(client, query));
    }

    private static FeatureQueryRequest LongQuery() => new()
    {
        Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
        Ids = [.. Enumerable.Range(1, 5000).Reverse().Select(id => (long)id)],
    };

    private static HonuaGrpcClient CreateSelectingClient(ICollection<Proto.QueryFeaturesRequest> requests, int lastExistingId = int.MaxValue)
    {
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client.Setup(c => c.QueryFeaturesStream(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) =>
            {
                requests.Add(request);
                return CreateAsyncServerStreamingCall([CreatePage(request.ObjectIds.Where(id => id <= lastExistingId).Select(id => (int)id), isLastPage: true)]);
            });
        client.Setup(c => c.QueryFeaturesAsync(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) =>
            {
                requests.Add(request);
                return CreateUnaryCall(Summarize(request));
            });
        return new HonuaGrpcClient(client.Object);
    }

    private static Proto.QueryFeaturesResponse Summarize(Proto.QueryFeaturesRequest request)
    {
        var response = new Proto.QueryFeaturesResponse();
        if (request.ReturnExtentOnly)
        {
            response.Extent = new Proto.Extent
            {
                Xmin = request.ObjectIds.Min(),
                Ymin = -request.ObjectIds.Max(),
                Xmax = request.ObjectIds.Max(),
                Ymax = -request.ObjectIds.Min(),
            };
        }
        else if (request.ReturnCountOnly)
        {
            response.Count = request.ObjectIds.Count;
        }
        else if (request.ReturnIdsOnly)
        {
            response.ObjectIds.AddRange(request.ObjectIds);
        }
        else
        {
            response.Features.AddRange(request.ObjectIds.Select(id => new Proto.Feature { Id = id }));
        }

        return response;
    }

    private static AsyncUnaryCall<T> CreateUnaryCall<T>(T response) => new(
        Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
}
