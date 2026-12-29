// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public partial class HonuaGrpcClientTests
{
    [Fact]
    public async Task ApplyEditsAsync_CallerCancels_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var client = new HonuaGrpcClient(CreateClientThatEndsInCancelledStatus(cancellation.Cancel).Object);

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.ApplyEditsAsync(new Models.ApplyEditsRequest { ServiceId = "svc", LayerId = 0, Deletes = [1] }, cancellation.Token));

        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    [Fact]
    public async Task ApplyEditsAsync_ServerCancels_ThrowsHonuaGrpcException()
    {
        var client = new HonuaGrpcClient(CreateClientThatEndsInCancelledStatus(beforeFailure: () => { }).Object);

        var error = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => client.ApplyEditsAsync(new Models.ApplyEditsRequest { ServiceId = "svc", LayerId = 0, Deletes = [1] }));

        Assert.Equal(StatusCode.Cancelled, error.StatusCode);
    }

    [Fact]
    public async Task QueryFeaturesStreamAsync_CallerCancels_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var client = new HonuaGrpcClient(CreateClientThatEndsInCancelledStatus(cancellation.Cancel).Object);

        await using var pages = client
            .QueryFeaturesStreamAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 }, cancellation.Token)
            .GetAsyncEnumerator();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pages.MoveNextAsync());
    }

    private static Mock<Proto.FeatureService.FeatureServiceClient> CreateClientThatEndsInCancelledStatus(Action beforeFailure)
    {
        var cancelled = new RpcException(new Status(StatusCode.Cancelled, "Call canceled"));
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client
            .Setup(c => c.ApplyEditsAsync(
                It.IsAny<Proto.ApplyEditsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback(beforeFailure)
            .Returns(CreateFaultedAsyncUnaryCall<Proto.ApplyEditsResponse>(cancelled, new Metadata()));
        client
            .Setup(c => c.QueryFeaturesStream(
                It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback(beforeFailure)
            .Returns(CreateFaultedAsyncServerStreamingCall<Proto.FeaturePage>(cancelled));
        return client;
    }
}
