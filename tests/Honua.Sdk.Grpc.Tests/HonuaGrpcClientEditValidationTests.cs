// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class HonuaGrpcClientEditValidationTests
{
    [Fact]
    public async Task ApplyEditsAsync_UpdateClearingTheGeometry_ThrowsInsteadOfKeepingIt()
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>().Object);

        await Assert.ThrowsAsync<NotSupportedException>(() => client.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
            Updates = [new FeatureEditFeature { ObjectId = 1, Geometry = JsonElement.Parse("null") }],
        }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("replay-key")]
    public async Task ApplyEditsAsync_NoEdits_ThrowsBeforeRpc(string? replayKey)
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var client = new HonuaGrpcClient(mockClient.Object);
        var request = new FeatureEditRequest { Source = new FeatureSource { ServiceId = "parks", LayerId = 2 }, DeleteObjectIds = [] };

        await Assert.ThrowsAsync<ArgumentException>(() => replayKey is null
            ? client.ApplyEditsAsync(request)
            : client.ApplyIdempotentEditsAsync(request, replayKey));
        mockClient.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ApplyEditsAsync_OnlyGlobalIdDeletes_AreSent()
    {
        Proto.ApplyEditsRequest? sent = null;
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient.Setup(client => client.ApplyEditsAsync(
            It.IsAny<Proto.ApplyEditsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback((Proto.ApplyEditsRequest request, Metadata _, DateTime? _, CancellationToken _) => sent = request)
            .Throws(new RpcException(new Status(StatusCode.NotFound, "The recorder has no server.")));

        await Assert.ThrowsAsync<HonuaGrpcException>(() => new HonuaGrpcClient(mockClient.Object).ApplyEditsAsync(
            new Models.ApplyEditsRequest { ServiceId = "parks", LayerId = 0, UseGlobalIds = true, DeleteGlobalIds = ["park-1"] }));

        Assert.Equal(["park-1"], sent?.DeleteGlobalIds);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("replay-key")]
    public async Task ApplyEditsAsync_ValidateOnly_RejectsBeforeRpc(string? replayKey)
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var client = new HonuaGrpcClient(mockClient.Object);
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "parks", LayerId = 2 },
            ValidateOnly = true,
            Adds = [new FeatureEditFeature()],
            Updates = [new FeatureEditFeature { ObjectId = 1 }],
            DeleteObjectIds = [42],
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => replayKey is null
            ? client.ApplyEditsAsync(request)
            : client.ApplyIdempotentEditsAsync(request, replayKey));
        mockClient.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ApplyEditsAsync_EditSession_IsRefusedBeforeRpc()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "parks", LayerId = 2 },
            Session = new FeatureEditSession { SessionId = "s", VersionName = "sprint" },
            DeleteObjectIds = [42],
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => new HonuaGrpcClient(mockClient.Object).ApplyEditsAsync(request));
        mockClient.VerifyNoOtherCalls();
    }
}
