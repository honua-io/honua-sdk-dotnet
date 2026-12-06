// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.Grpc;

/// <summary>Native gRPC <c>SceneService</c> client for canonical scene discovery, resolution, and typed <c>TileService</c> delivery.</summary>
public interface IHonuaSceneGrpcClient
{
    /// <summary>Lists 3D scenes from gRPC <c>SceneService.ListScenes</c> with independent serving format and content kind.</summary>
    Task<HonuaSceneGrpcListResponse> ListScenesAsync(
        HonuaSceneGrpcListRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Gets credential-free metadata for a single 3D scene from gRPC <c>SceneService.GetScene</c>.</summary>
    Task<HonuaSceneGrpcMetadata> GetSceneAsync(
        string sceneId,
        CancellationToken cancellationToken = default);

    /// <summary>Resolves runtime endpoints and discriminated delivery transports from gRPC <c>SceneService.ResolveScene</c>.</summary>
    Task<HonuaSceneGrpcResolution> ResolveSceneAsync(
        string sceneId,
        CancellationToken cancellationToken = default);

    /// <summary>Opens a bound gRPC <c>TileService</c> delivery client from a resolved <see cref="HonuaSceneGrpcTileDelivery"/>.</summary>
    IHonuaSceneTileGrpcClient OpenTileDelivery(HonuaSceneGrpcTileDelivery delivery);
}
