// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public partial class HonuaGrpcClientTests
{
    [Fact]
    public async Task DownloadReplicaPagesAsync_FromACheckpoint_ReadsEveryPageThroughTheGrpcClient()
    {
        var requests = new List<Proto.DownloadReplicaPageRequest>();

        var pages = await CreateTwoPageReplicaClient(requests)
            .DownloadReplicaPagesAsync(new Models.DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, Checkpoint = "cp-0" })
            .ToListAsync();

        Assert.Equal("cp-1", pages[^1].Checkpoint);
        Assert.Equal([("cp-0", ""), ("", "page-2")], requests.Select(request => (request.Checkpoint, request.PageToken)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 5)]
    [InlineData(500, 500)]
    [InlineData(501, 500)]
    [InlineData(5000, 500)]
    public async Task DownloadReplicaPagesAsync_AsksForNoMoreThanTheServerSendsInOnePage(int pageSize, int requestedSize)
    {
        var requests = new List<Proto.DownloadReplicaPageRequest>();

        await CreateTwoPageReplicaClient(requests)
            .DownloadReplicaPagesAsync(new Models.DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, PageSize = pageSize })
            .ToListAsync();

        Assert.Equal([requestedSize, requestedSize], requests.Select(request => request.PageSize));
    }

    private static HonuaGrpcClient CreateTwoPageReplicaClient(List<Proto.DownloadReplicaPageRequest> requests)
    {
        var service = new Mock<Proto.FeatureService.FeatureServiceClient>();
        service
            .Setup(client => client.DownloadReplicaPageAsync(
                It.IsAny<Proto.DownloadReplicaPageRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns<Proto.DownloadReplicaPageRequest, Metadata, DateTime?, CancellationToken>((request, _, _, _) =>
            {
                requests.Add(request);
                return CreateAsyncUnaryCall(requests.Count == 1
                    ? new Proto.DownloadReplicaPageResponse { NextPageToken = "page-2" }
                    : new Proto.DownloadReplicaPageResponse { Checkpoint = "cp-1" });
            });

        return new HonuaGrpcClient(service.Object);
    }
}
