// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Scenes;

namespace Honua.Sdk.Abstractions.Scenes;

/// <summary>Client contract for discovering Honua 3D scene metadata, canonical catalog endpoints, and protected asset sessions.</summary>
public interface IHonuaSceneClient
{
    /// <summary>Lists scenes visible to the current SDK credentials.</summary>
    Task<IReadOnlyList<HonuaSceneSummary>> ListScenesAsync(
        HonuaSceneListRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Gets metadata for a single scene.</summary>
    Task<HonuaSceneMetadata> GetSceneAsync(string sceneId, CancellationToken cancellationToken = default);

    /// <summary>Resolves a scene into client-ready URLs for renderers such as CesiumJS or <c>&lt;honua-scene&gt;</c>.</summary>
    Task<HonuaSceneResolution> ResolveSceneAsync(
        string sceneId,
        HonuaSceneResolveRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Lists scenes using the canonical discovery contract (<c>GET /api/scenes</c>).</summary>
    Task<IReadOnlyList<HonuaSceneCatalogSummary>> ListSceneCatalogAsync(
        HonuaSceneCatalogListRequest? request = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support canonical scene catalog discovery.");

    /// <summary>Fetches canonical, credential-free scene metadata from <c>GET /api/scenes/{sceneId}</c>.</summary>
    Task<HonuaSceneCatalogMetadata> GetSceneCatalogAsync(
        string sceneId,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support canonical scene catalog metadata.");

    /// <summary>Resolves canonical, credential-free runtime endpoints from <c>GET /api/scenes/{sceneId}/resolve</c>.</summary>
    Task<HonuaSceneCatalogResolution> ResolveSceneCatalogAsync(
        string sceneId,
        HonuaSceneCatalogResolveRequest? request = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support canonical scene catalog resolution.");

    /// <summary>Creates an opaque, non-serializable asset session bound to a protected resolved endpoint.</summary>
    IHonuaSceneAssetSession CreateAssetSession(
        string sceneId,
        HonuaSceneResolvedEndpoint endpoint,
        HonuaSceneAssetSessionOptions? options = null)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support protected scene asset sessions.");

    /// <summary>Creates an opaque, non-serializable asset session bound to a protected endpoint from a resolution.</summary>
    IHonuaSceneAssetSession CreateAssetSession(
        HonuaSceneCatalogResolution resolution,
        HonuaSceneResolvedEndpoint endpoint,
        HonuaSceneAssetSessionOptions? options = null)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support protected scene asset sessions.");

    /// <summary>Opens an opaque asset session for a protected endpoint and acquires an initial access envelope.</summary>
    Task<IHonuaSceneAssetSession> OpenAssetSessionAsync(
        string sceneId,
        HonuaSceneResolvedEndpoint endpoint,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support protected scene asset sessions.");

    /// <summary>Opens an opaque asset session for a protected endpoint from a resolution and acquires an initial envelope.</summary>
    Task<IHonuaSceneAssetSession> OpenAssetSessionAsync(
        HonuaSceneCatalogResolution resolution,
        HonuaSceneResolvedEndpoint endpoint,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This IHonuaSceneClient implementation does not support protected scene asset sessions.");
}
