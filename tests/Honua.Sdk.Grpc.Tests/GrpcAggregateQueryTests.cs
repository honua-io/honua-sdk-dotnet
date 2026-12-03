// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class GrpcAggregateQueryTests
{
    [Theory]
    [InlineData("statistics")]
    [InlineData("group-by")]
    public async Task QueryAsync_WithAggregates_FailsLocallyAndNamesTheRestAlternative(string aggregate)
    {
        var stub = new Mock<Proto.FeatureService.FeatureServiceClient>(MockBehavior.Strict);
        var client = new HonuaGrpcClient(stub.Object);

        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(AggregateQuery(aggregate)));

        Assert.Contains("GeoServices FeatureServer", exception.Message, StringComparison.Ordinal);
        Assert.Contains("UseGeoServices", exception.Message, StringComparison.Ordinal);
    }

    private static FeatureQueryRequest AggregateQuery(string aggregate)
    {
        var request = new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 } };
        return aggregate == "statistics"
            ? request with
            {
                OutStatistics = [new FeatureQueryStatistic { OnField = "area", StatisticType = FeatureStatisticType.Sum, OutField = "total" }],
            }
            : request with { GroupBy = ["zone"] };
    }
}
