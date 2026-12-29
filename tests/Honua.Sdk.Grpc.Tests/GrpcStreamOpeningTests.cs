// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class GrpcStreamOpeningTests
{
    [Fact]
    public async Task QueryFeaturesStreamAsync_OpeningFails_ThrowsHonuaGrpcException()
    {
        var error = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => ReadFeaturesAsync(StatusCode.Unavailable, CancellationToken.None));

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.IsType<RpcException>(error.InnerException);
    }

    [Fact]
    public async Task QueryFeaturesStreamAsync_CallerCancelsWhileOpening_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ReadFeaturesAsync(StatusCode.Cancelled, cancellation.Token));
    }

    [Fact]
    public async Task StreamTilesAsync_OpeningFails_ThrowsHonuaGrpcException()
    {
        var tiles = new Mock<Proto.TileService.TileServiceClient>();
        tiles
            .Setup(c => c.StreamTiles(
                It.IsAny<Proto.StreamTilesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "no connection")));
        var delivery = HonuaSceneTileGrpcClientTests.CreateDelivery(
            "downtown-buildings", HonuaGrpcTransport.GrpcWeb, new Uri("https://maps.example.test"));
        await using var client = new HonuaSceneTileGrpcClient(delivery, tiles.Object, new Metadata());
        await using var stream = client.StreamTilesAsync().GetAsyncEnumerator();

        var error = await Assert.ThrowsAsync<HonuaGrpcException>(async () => await stream.MoveNextAsync());

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
    }

    private static async Task ReadFeaturesAsync(StatusCode openingStatus, CancellationToken cancellationToken)
    {
        var features = new Mock<Proto.FeatureService.FeatureServiceClient>();
        features
            .Setup(c => c.QueryFeaturesStream(
                It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(openingStatus, "no connection")));
        var client = new HonuaGrpcClient(features.Object);
        await using var pages = client
            .QueryFeaturesStreamAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 }, cancellationToken)
            .GetAsyncEnumerator(CancellationToken.None);

        await pages.MoveNextAsync();
    }
}
