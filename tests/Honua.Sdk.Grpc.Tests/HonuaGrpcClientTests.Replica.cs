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

        var pages = await new HonuaGrpcClient(service.Object)
            .DownloadReplicaPagesAsync(new Models.DownloadReplicaPageRequest { ServiceId = "parcels", LayerId = 0, Checkpoint = "cp-0" })
            .ToListAsync();

        Assert.Equal("cp-1", pages[^1].Checkpoint);
        Assert.Equal([("cp-0", ""), ("", "page-2")], requests.Select(request => (request.Checkpoint, request.PageToken)));
    }
}
