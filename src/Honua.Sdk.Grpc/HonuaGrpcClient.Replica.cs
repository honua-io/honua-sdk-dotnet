// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc.Conversion;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    private const int MostChangesInOneReplicaPage = 500;

    /// <summary>Downloads a single checkpointed replica page from the feature service.</summary>
    public Task<Models.DownloadReplicaPageResponse> DownloadReplicaPageAsync(
        Models.DownloadReplicaPageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ServiceId);
        ArgumentOutOfRangeException.ThrowIfNegative(request.PageSize);
        if (request.Checkpoint is not null && request.PageToken is not null)
        {
            throw new ArgumentException("Specify either a completed checkpoint or a page continuation.", nameof(request));
        }

        var wire = new Proto.DownloadReplicaPageRequest
        {
            ServiceId = request.ServiceId,
            LayerId = request.LayerId,
            PageSize = Math.Min(request.PageSize, MostChangesInOneReplicaPage),
        };
        if (request.Checkpoint is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(request.Checkpoint);
            wire.Checkpoint = request.Checkpoint;
        }
        if (request.PageToken is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(request.PageToken);
            wire.PageToken = request.PageToken;
        }

        return ExecuteUnaryAsync(
            new UnaryRpcSpec<Proto.DownloadReplicaPageResponse, Models.DownloadReplicaPageResponse>(
                "DownloadReplicaPage",
                (metadata, deadline, token) => _client.DownloadReplicaPageAsync(wire, metadata, deadline, token),
                ProtoAdapter.FromProtoReplicaPage),
            cancellationToken);
    }
}
