// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Scenes;

namespace Honua.Sdk.Abstractions.Scenes;

/// <summary>Opaque, non-serializable host-local session contract for fetching protected Honua scene root and nested assets.</summary>
public interface IHonuaSceneAssetSession : IDisposable
{
    /// <summary>Stable scene identifier bound to this session.</summary>
    string SceneId { get; }

    /// <summary>Credential-free root asset endpoint URL from canonical scene resolution.</summary>
    Uri EndpointUrl { get; }

    /// <summary>Returns a credential-free snapshot of the current session state.</summary>
    HonuaSceneAssetSessionSnapshot GetSnapshot();

    /// <summary>Returns whether the target URI canonicalizes cleanly within an active server-authored asset scope.</summary>
    bool IsUriInScope(Uri targetUri);

    /// <summary>Resolves a relative or absolute nested asset reference against <see cref="EndpointUrl"/>.</summary>
    Uri ResolveAssetUri(string relativeAssetPath);

    /// <summary>Ensures an active, unexpired access envelope is loaded in host memory.</summary>
    Task<HonuaSceneAssetSessionSnapshot> EnsureAccessAsync(CancellationToken cancellationToken = default);

    /// <summary>Forces a fresh access-envelope acquisition using the server-advertised acquisition affordance.</summary>
    Task<HonuaSceneAssetSessionSnapshot> RefreshAccessAsync(CancellationToken cancellationToken = default);

    /// <summary>Fetches a protected root or nested scene asset resolved against <see cref="EndpointUrl"/>.</summary>
    Task<HttpResponseMessage> FetchAssetAsync(
        string relativeAssetPath,
        HttpMethod? method = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches a protected root or nested scene asset at the specified URI.</summary>
    Task<HttpResponseMessage> FetchAssetAsync(
        Uri assetUri,
        HttpMethod? method = null,
        CancellationToken cancellationToken = default);

    /// <summary>Sends an asset HTTP request through the session's scoped credential and redirect-stripping pipeline.</summary>
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken = default);

    /// <summary>Creates an opaque <see cref="HttpMessageHandler"/> bound to this session for standard <see cref="HttpClient"/> use.</summary>
    HttpMessageHandler CreateMessageHandler(HttpMessageHandler? innerHandler = null);
}
