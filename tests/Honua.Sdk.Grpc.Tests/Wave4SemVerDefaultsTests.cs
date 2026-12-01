// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc.Conversion;
using Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.Grpc.Tests;

public sealed class Wave4SemVerDefaultsTests
{
    [Fact]
    public void ApplyEditsRequests_DefaultRollbackOnFailureToTrue()
    {
        var grpcSingle = new ApplyEditsRequest { ServiceId = "parcels", LayerId = 0 };
        var grpcService = new ApplyServiceEditsRequest { ServiceId = "parcels" };
        var abstractions = new Honua.Sdk.Abstractions.Features.ApplyEditsRequest
        {
            ServiceId = "parcels",
            LayerId = 0,
        };

        Assert.True(grpcSingle.RollbackOnFailure);
        Assert.True(grpcService.RollbackOnFailure);
        Assert.True(abstractions.RollbackOnFailure);
    }

    [Fact]
    public void QueryFeaturesRequest_CanonicalProperties_MapToProtoFields()
    {
        var request = new QueryFeaturesRequest
        {
            ServiceId = "parcels",
            LayerId = 0,
            Ids = [10, 20],
            Fields = ["id", "name"],
            IncludeGeometry = false,
            OutputCrs = new SpatialReference { Wkid = 3857 },
            Offset = 5,
            Limit = 25,
        };

        var proto = ProtoAdapter.ToProtoRequest(request);

        Assert.Equal([10L, 20L], proto.ObjectIds);
        Assert.Equal(["id", "name"], proto.OutFields);
        Assert.False(proto.ReturnGeometry);
        Assert.Equal(3857, proto.OutSr.Wkid);
        Assert.Equal(5, proto.ResultOffsetLong);
        Assert.Equal(25, proto.ResultRecordCountLong);
    }
}
