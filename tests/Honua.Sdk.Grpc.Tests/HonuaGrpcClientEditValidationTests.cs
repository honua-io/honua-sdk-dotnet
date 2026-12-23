// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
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
}
