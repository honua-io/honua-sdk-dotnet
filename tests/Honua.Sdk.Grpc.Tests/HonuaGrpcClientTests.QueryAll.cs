// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public partial class HonuaGrpcClientTests
{
    [Fact]
    public async Task Source_QueryAll_UsesUnaryResponsesForIdsExtentAndZeroCount()
    {
        var offsets = new List<long>();
        var source = CreateUnarySource(request =>
        {
            if (request.ReturnExtentOnly)
            {
                return new Proto.QueryFeaturesResponse { Extent = new Proto.Extent { Xmin = 1, Xmax = 2 } };
            }

            if (request.ReturnCountOnly)
            {
                return new Proto.QueryFeaturesResponse { Count = 0 };
            }

            Assert.True(request.ReturnIdsOnly);
            offsets.Add(request.ResultOffsetLong);
            var first = request.ResultOffsetLong == 1;
            var response = new Proto.QueryFeaturesResponse { ExceededTransferLimit = first };
            response.ObjectIds.AddRange(first ? [2L, 3L] : [4L, 5L]);
            return response;
        });

        var ids = await source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true, Offset = 1, Limit = 3 });
        var extent = await source.QueryAllAsync(new SourceQuery { ReturnExtentOnly = true });
        var count = await source.QueryAllAsync(new SourceQuery { ReturnCountOnly = true });

        Assert.Equal([1L, 3L], offsets);
        Assert.Equal([2L, 3L, 4L], ids.ObjectIds);
        Assert.True(ids.HasMoreResults);
        Assert.Equal(1, extent.Extent?.MinX);
        Assert.Equal(0, count.NumberMatched);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("repeated")]
    public async Task Source_QueryAll_StopsWhenGrpcIdsDoNotAdvance(string mode)
    {
        var response = new Proto.QueryFeaturesResponse { ExceededTransferLimit = true };
        if (mode == "repeated")
        {
            response.ObjectIds.Add(1);
        }

        var source = CreateUnarySource(_ => response);

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true }));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    [Theory]
    [InlineData(2L, 3L)]
    [InlineData(3L, 2L)]
    [InlineData(3L, 3L)]
    public async Task Source_QueryAll_RejectsDuplicateGrpcIdsWithinOrAcrossPages(long firstId, long secondId)
    {
        var source = CreateUnarySource(request =>
        {
            var firstPage = request.ResultOffsetLong == 0;
            var response = new Proto.QueryFeaturesResponse { ExceededTransferLimit = firstPage };
            response.ObjectIds.AddRange(firstPage ? [1L, 2L] : [firstId, secondId]);
            return response;
        });

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(
            () => source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true }));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    private static HonuaSource CreateUnarySource(Func<Proto.QueryFeaturesRequest, Proto.QueryFeaturesResponse> respond)
    {
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client.Setup(c => c.QueryFeaturesAsync(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) =>
                CreateAsyncUnaryCall(respond(request)));
        return new HonuaSource(new SourceDescriptor
        {
            Id = "parks/0",
            Protocol = FeatureProtocolIds.Grpc,
            Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 }
        }, new HonuaGrpcClient(client.Object));
    }
}
