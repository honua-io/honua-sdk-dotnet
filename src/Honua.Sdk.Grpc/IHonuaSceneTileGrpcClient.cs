// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.Grpc;

/// <summary>Bound gRPC <c>TileService</c> client opened from a resolved <see cref="HonuaSceneGrpcTileDelivery"/>.</summary>
public interface IHonuaSceneTileGrpcClient : IDisposable, IAsyncDisposable
{
    /// <summary>Stable scene identifier bound from scene resolution.</summary>
    string SceneId { get; }

    /// <summary>Credential-free target URI selected by scene resolution.</summary>
    Uri TargetUri { get; }

    /// <summary>Closed gRPC wire transport profile selected by scene resolution.</summary>
    HonuaGrpcTransport TransportProfile { get; }

    /// <summary>Fetches a single 3D tile payload for a node in the bound scene via <c>TileService.GetTile</c>.</summary>
    Task<HonuaSceneTile> GetTileAsync(
        string nodeId,
        CancellationToken cancellationToken = default);

    /// <summary>Streams 3D tile payloads for the bound scene via <c>TileService.StreamTiles</c>.</summary>
    IAsyncEnumerable<HonuaSceneTile> StreamTilesAsync(
        HonuaSceneTileStreamRequest? request = null,
        CancellationToken cancellationToken = default);
}
