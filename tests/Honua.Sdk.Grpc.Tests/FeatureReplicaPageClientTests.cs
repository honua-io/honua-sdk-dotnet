// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Grpc.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public class FeatureReplicaPageClientTests
{
    [Fact]
    public void AddHonuaGrpc_RegistersSharedReplicaPageClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaGrpc(options => options.BaseAddress = new Uri("http://localhost:5000"));

        using var provider = services.BuildServiceProvider();
        var grpcClient = provider.GetRequiredService<IHonuaGrpcClient>();
        var replicaClient = provider.GetRequiredService<IFeatureReplicaPageClient>();

        Assert.Same(grpcClient, replicaClient);
    }

    [Fact]
    public async Task DownloadReplicaPageAsync_RejectsNullRequest()
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>().Object);
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.DownloadReplicaPageAsync(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task DownloadReplicaPageAsync_RejectsBlankServiceId(string serviceId)
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>().Object);
        await Assert.ThrowsAsync<ArgumentException>(() => client.DownloadReplicaPageAsync(
            new DownloadReplicaPageRequest { ServiceId = serviceId, LayerId = 1 }));
    }

    [Fact]
    public async Task DownloadReplicaPageAsync_RejectsNegativePageSize()
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>().Object);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.DownloadReplicaPageAsync(
            new DownloadReplicaPageRequest { ServiceId = "parks", LayerId = 1, PageSize = -1 }));
    }

    [Fact]
    public async Task DownloadReplicaPageAsync_RejectsBothCheckpointAndPageToken()
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>().Object);
        await Assert.ThrowsAsync<ArgumentException>(() => client.DownloadReplicaPageAsync(
            new DownloadReplicaPageRequest
            {
                ServiceId = "parks",
                LayerId = 1,
                Checkpoint = "synced-1",
                PageToken = "page-2",
            }));
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData(null, "   ")]
    public async Task DownloadReplicaPageAsync_RejectsWhitespaceTokens(string? checkpoint, string? pageToken)
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>().Object);
        await Assert.ThrowsAsync<ArgumentException>(() => client.DownloadReplicaPageAsync(
            new DownloadReplicaPageRequest
            {
                ServiceId = "parks",
                LayerId = 1,
                Checkpoint = checkpoint,
                PageToken = pageToken,
            }));
    }
}
