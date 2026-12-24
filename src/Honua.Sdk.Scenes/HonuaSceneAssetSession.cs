// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Scenes;

namespace Honua.Sdk.Scenes;

/// <summary>Opaque, non-serializable host-local session for fetching protected Honua scene root and nested assets.</summary>
[JsonConverter(typeof(HonuaSceneAssetSessionJsonConverter))]
public sealed partial class HonuaSceneAssetSession : IHonuaSceneAssetSession, IAsyncDisposable
{
    private readonly Func<SceneAccessEnvelopeRequest, CancellationToken, Task<SceneAccessEnvelopeState>> _acquireEnvelope;
    private readonly HonuaSceneAccessSessionAffordance _affordance;
    private readonly HonuaSceneAssetSessionOptions _options;
    private readonly HonuaSceneAssetDispatcher _dispatcher;
    private readonly RequestTimeouts _timeouts;
    private readonly TimeProvider _timeProvider;
    private readonly HttpMessageHandler? _ownedHandler;
    private readonly HttpMessageInvoker _defaultInvoker;
    private readonly Lock _stateLock = new();

    private SceneAccessEnvelopeState? _activeEnvelope;
    private HonuaSceneAssetSessionStatus _status = HonuaSceneAssetSessionStatus.Idle;
    private int _refreshCount;
    private int _generation;
    private bool _disposed;

    internal HonuaSceneAssetSession(
        SceneAccessEnvelopeRequest binding,
        Func<SceneAccessEnvelopeRequest, CancellationToken, Task<SceneAccessEnvelopeState>> acquireEnvelope,
        RequestTimeouts timeouts)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(acquireEnvelope);

        ValidateBinding(binding);

        SceneId = binding.SceneId.Trim();
        EndpointUrl = binding.EndpointUrl;
        _affordance = binding.Affordance;
        _options = binding.Options;
        _dispatcher = new HonuaSceneAssetDispatcher(SceneId, binding.Options);
        _timeouts = timeouts;
        _timeProvider = binding.Options.TimeProvider ?? TimeProvider.System;
        _acquireEnvelope = acquireEnvelope;

        if (binding.Options.AssetInnerHandler is not null)
        {
            ValidateInnerHandler(binding.Options.AssetInnerHandler);
            _defaultInvoker = new HttpMessageInvoker(binding.Options.AssetInnerHandler, disposeHandler: false);
            return;
        }

        _ownedHandler = HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler();
        _defaultInvoker = new HttpMessageInvoker(_ownedHandler, disposeHandler: false);
    }

    /// <summary>Stable scene identifier bound to this session.</summary>
    public string SceneId { get; }

    /// <summary>Credential-free root asset endpoint URL from canonical scene resolution.</summary>
    public Uri EndpointUrl { get; }

    /// <summary>Returns a credential-free snapshot of the current session state.</summary>
    public HonuaSceneAssetSessionSnapshot GetSnapshot()
    {
        lock (_stateLock)
        {
            return BuildSnapshotLocked();
        }
    }

    /// <summary>Returns whether the target URI canonicalizes cleanly within an active server-authored asset scope.</summary>
    public bool IsUriInScope(Uri targetUri)
    {
        ArgumentNullException.ThrowIfNull(targetUri);
        var envelope = GetActiveEnvelopeOrNull();
        return envelope is not null &&
            HonuaSceneUriSecurity.TryCanonicalizeTargetUri(targetUri, out var canonical) &&
            canonical is not null &&
            envelope.MatchesScope(canonical);
    }

    /// <summary>Resolves a relative or absolute nested asset reference against <see cref="EndpointUrl"/>.</summary>
    public Uri ResolveAssetUri(string relativeAssetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeAssetPath);

        return Uri.TryCreate(EndpointUrl, relativeAssetPath.Trim(), out var resolved)
            ? resolved
            : throw SceneFailures.Rejected("The nested scene asset reference is not a valid address.");
    }

    /// <summary>Ensures an active, unexpired access envelope is loaded in host memory.</summary>
    public async Task<HonuaSceneAssetSessionSnapshot> EnsureAccessAsync(CancellationToken cancellationToken = default)
    {
        _ = await AcquireOrReuseEnvelopeAsync(RefreshMode.Proactive, expectedGeneration: null, cancellationToken)
            .ConfigureAwait(false);
        return GetSnapshot();
    }

    /// <summary>Forces a fresh access-envelope acquisition using the server-advertised <c>POST</c> affordance.</summary>
    public async Task<HonuaSceneAssetSessionSnapshot> RefreshAccessAsync(CancellationToken cancellationToken = default)
    {
        _ = await AcquireOrReuseEnvelopeAsync(RefreshMode.Forced, expectedGeneration: null, cancellationToken)
            .ConfigureAwait(false);
        return GetSnapshot();
    }

    /// <summary>Fetches a protected root or nested scene asset resolved against <see cref="EndpointUrl"/>.</summary>
    public Task<HttpResponseMessage> FetchAssetAsync(
        string relativeAssetPath,
        HttpMethod? method = null,
        CancellationToken cancellationToken = default)
        => FetchAssetAsync(ResolveAssetUri(relativeAssetPath), method, cancellationToken);

    /// <summary>Fetches a protected root or nested scene asset at the specified URI.</summary>
    public async Task<HttpResponseMessage> FetchAssetAsync(
        Uri assetUri,
        HttpMethod? method = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assetUri);

        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, assetUri);
        return await SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends an asset HTTP request through the session's scoped credential and redirect-stripping pipeline.</summary>
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendWithInvokerAsync(request, _defaultInvoker, cancellationToken);
    }

    /// <summary>Creates an opaque <see cref="HttpMessageHandler"/> bound to this session for standard <see cref="HttpClient"/> use.</summary>
    public HttpMessageHandler CreateMessageHandler(HttpMessageHandler? innerHandler = null)
    {
        EnsureNotDisposed();
        if (innerHandler is not null)
        {
            ValidateInnerHandler(innerHandler);
        }

        return new HonuaSceneAssetMessageHandler(this, innerHandler);
    }

    /// <summary>Returns a credential-redacted summary of this session.</summary>
    public override string ToString()
    {
        var snapshot = GetSnapshot();
        return $"HonuaSceneAssetSession {{ SceneId = {snapshot.SceneId}, Status = {snapshot.Status}, Generation = {snapshot.Generation}, Token = [redacted] }}";
    }

    /// <summary>Disposes the session, clears in-memory credentials, and releases owned resources.</summary>
    public void Dispose()
    {
        HonuaSceneAssetSessionSnapshot snapshotToNotify;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _activeEnvelope = null;
            _status = HonuaSceneAssetSessionStatus.Disposed;
            snapshotToNotify = BuildSnapshotLocked();
        }

        _refresh?.Fail(Disposed());
        _refresh?.Cancel();
        _refresh?.Dispose();
        NotifySnapshot(snapshotToNotify);
        _defaultInvoker.Dispose();
        _ownedHandler?.Dispose();
    }

    /// <summary>Asynchronously disposes the session, clears in-memory credentials, and releases owned resources.</summary>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    internal async Task<HttpResponseMessage> SendWithHandlerAsync(
        HttpRequestMessage request,
        HttpMessageHandler innerHandler,
        CancellationToken cancellationToken)
    {
        using var invoker = new HttpMessageInvoker(innerHandler, disposeHandler: false);
        return await SendWithInvokerAsync(request, invoker, cancellationToken).ConfigureAwait(false);
    }

    internal async Task<HttpResponseMessage> SendWithInvokerAsync(
        HttpRequestMessage request,
        HttpMessageInvoker invoker,
        CancellationToken cancellationToken)
    {
        EnsureNotDisposed();
        cancellationToken.ThrowIfCancellationRequested();

        var initialTarget = ResolveRequestUri(request.RequestUri);
        using var described = new HttpRequestMessage(request.Method, EndpointUrl);
        var limits = new RequestLimits(described, _timeouts);
        var bufferedContent = await HonuaSceneAssetDispatcher.BufferContentAsync(request.Content, cancellationToken)
            .ConfigureAwait(false);
        var envelope = await AcquireOrReuseEnvelopeAsync(RefreshMode.Proactive, expectedGeneration: null, cancellationToken)
            .ConfigureAwait(false);

        var firstAttempt = await _dispatcher.ExecuteWithRedirectsAsync(
            new AssetDispatchContext(request, initialTarget, bufferedContent, envelope, invoker, new AssetLimits(described, limits)),
            EnsureNotDisposed,
            cancellationToken).ConfigureAwait(false);

        if (firstAttempt.Response.StatusCode != HttpStatusCode.Unauthorized || !firstAttempt.WasInScope)
        {
            return firstAttempt.Response;
        }

        firstAttempt.Response.Dispose();

        var refreshed = await AcquireOrReuseEnvelopeAsync(RefreshMode.Forced, envelope.Generation, cancellationToken)
            .ConfigureAwait(false);
        var retryAttempt = await _dispatcher.ExecuteWithRedirectsAsync(
            new AssetDispatchContext(request, initialTarget, bufferedContent, refreshed, invoker, new AssetLimits(described, limits)),
            EnsureNotDisposed,
            cancellationToken).ConfigureAwait(false);

        return retryAttempt.Response;
    }

    private static void ValidateInnerHandler(HttpMessageHandler handler)
    {
        HttpMessageHandler? current = handler;
        while (current is not null)
        {
            if (current is SocketsHttpHandler { AllowAutoRedirect: true } or HttpClientHandler { AllowAutoRedirect: true })
            {
                throw SceneFailures.Misconfigured(
                    "Supplied scene asset HTTP handlers must disable AllowAutoRedirect so redirects cannot bypass credential scope validation.");
            }

            current = current is DelegatingHandler delegating ? delegating.InnerHandler : null;
        }
    }

    private sealed class HonuaSceneAssetMessageHandler(
        HonuaSceneAssetSession session,
        HttpMessageHandler? innerHandler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            return innerHandler is not null
                ? session.SendWithHandlerAsync(request, innerHandler, cancellationToken)
                : session.SendAsync(request, cancellationToken);
        }
    }
}
