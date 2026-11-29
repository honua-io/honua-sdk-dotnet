// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc;

/// <summary>Reads resumable snapshots and changes from the Geo gRPC feature service.</summary>
public interface IFeatureReplicaPageClient
{
    /// <summary>Downloads a single page. Persist its token with the corresponding local changes.</summary>
    Task<Models.DownloadReplicaPageResponse> DownloadReplicaPageAsync(
        Models.DownloadReplicaPageRequest request, CancellationToken cancellationToken = default);
}
