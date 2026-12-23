// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Conversion;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class EmptyIdSelectionTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ToProtoRequest_EveryIdListIsEmpty_SelectsNoRows(bool hasIds, bool hasGlobalIds)
    {
        var request = ProtoAdapter.ToProtoRequest(Query() with
        {
            Ids = hasIds ? [] : null,
            GlobalIds = hasGlobalIds ? [] : null,
        });

        Assert.Equal("1=0", request.Where);
    }

    [Fact]
    public void ToProtoRequest_NoIdListOrOneWithIds_KeepsTheFilter()
    {
        Assert.Equal("a=1", ProtoAdapter.ToProtoRequest(Query()).Where);
        Assert.Equal("a=1", ProtoAdapter.ToProtoRequest(Query() with { Ids = [], GlobalIds = ["g"] }).Where);
        Assert.Equal("a=1", ProtoAdapter.ToProtoRequest(Query() with { Ids = [1], GlobalIds = [] }).Where);
    }

    [Theory]
    [InlineData(true, false, "1=0")]
    [InlineData(false, true, "1=0")]
    [InlineData(false, false, "a=1")]
    public async Task QueryAsync_SharedEmptyIdList_SelectsNoRows(bool hasIds, bool hasFeatureIds, string where)
    {
        Proto.QueryFeaturesRequest? sent = null;
        var service = new Mock<Proto.FeatureService.FeatureServiceClient>();
        service.Setup(c => c.QueryFeaturesAsync(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<global::Grpc.Core.Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback((Proto.QueryFeaturesRequest request, global::Grpc.Core.Metadata _, DateTime? _, CancellationToken _) => sent = request)
            .Returns(new global::Grpc.Core.AsyncUnaryCall<Proto.QueryFeaturesResponse>(
                Task.FromResult(new Proto.QueryFeaturesResponse()),
                Task.FromResult(new global::Grpc.Core.Metadata()),
                () => global::Grpc.Core.Status.DefaultSuccess,
                () => [],
                () => { }));

        await new HonuaGrpcClient(service.Object).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Filter = "a=1",
            Ids = hasIds ? [] : null,
            FeatureIds = hasFeatureIds ? [] : null,
        });

        Assert.Equal(where, sent?.Where);
    }

    private static Models.QueryFeaturesRequest Query() => new() { ServiceId = "svc", LayerId = 0, Where = "a=1" };
}
