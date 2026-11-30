// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Conversion;

internal static partial class ProtoAdapter
{
    internal static Models.DownloadReplicaPageResponse FromProtoReplicaPage(Proto.DownloadReplicaPageResponse response)
    {
        var checkpoint = response.HasCheckpoint ? response.Checkpoint : null;
        var nextPageToken = response.HasNextPageToken ? response.NextPageToken : null;
        if ((checkpoint is null) == (nextPageToken is null) ||
            string.IsNullOrWhiteSpace(checkpoint ?? nextPageToken))
        {
            throw new HonuaGrpcException(
                StatusCode.DataLoss,
                "A replica page must contain exactly one nonempty checkpoint or continuation.");
        }

        var context = new FeatureDecodeContext(null, null, GrpcGeometryConverter.ReadSpatialReference(response.SpatialReference));
        return new Models.DownloadReplicaPageResponse
        {
            Upserts = response.Upserts.Select(feature => ConvertFeature(feature, context)).ToArray(),
            DeletedObjectIds = response.DeletedObjectIds.ToArray(),
            NextPageToken = nextPageToken,
            Checkpoint = checkpoint,
            SpatialReference = response.SpatialReference is null ? null : ConvertSpatialReference(response.SpatialReference),
        };
    }
}
