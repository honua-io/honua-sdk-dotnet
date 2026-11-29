// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Conversion;

internal static partial class ProtoAdapter
{
    internal static Models.DownloadReplicaPageResponse FromProtoReplicaPage(Proto.DownloadReplicaPageResponse response)
    {
        if (response.HasCheckpoint == response.HasNextPageToken ||
            string.IsNullOrWhiteSpace(response.HasCheckpoint ? response.Checkpoint : response.NextPageToken))
        {
            throw new InvalidDataException("A replica page must contain exactly one nonempty checkpoint or continuation.");
        }

        var context = new FeatureDecodeContext(null, null, GrpcGeometryConverter.ReadSpatialReference(response.SpatialReference));
        return new Models.DownloadReplicaPageResponse
        {
            Upserts = response.Upserts.Select(feature => ConvertFeature(feature, context)).ToArray(),
            DeletedObjectIds = response.DeletedObjectIds.ToArray(),
            NextPageToken = response.HasNextPageToken ? response.NextPageToken : null,
            Checkpoint = response.HasCheckpoint ? response.Checkpoint : null,
            SpatialReference = response.SpatialReference is null ? null : ConvertSpatialReference(response.SpatialReference),
        };
    }
}
