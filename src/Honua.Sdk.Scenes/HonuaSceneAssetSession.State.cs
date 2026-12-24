// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Scenes;

public sealed partial class HonuaSceneAssetSession
{
    private SceneAccessEnvelopeState? GetActiveEnvelopeOrNull()
    {
        lock (_stateLock)
        {
            return _disposed ? null : _activeEnvelope;
        }
    }

    private Uri ResolveRequestUri(Uri? requestUri)
    {
        if (requestUri is null)
        {
            throw SceneFailures.Rejected("Scene asset request must specify a RequestUri.");
        }

        if (requestUri.IsAbsoluteUri)
        {
            return requestUri;
        }

        return Uri.TryCreate(EndpointUrl, requestUri, out var resolved)
            ? resolved
            : throw SceneFailures.Rejected("The relative scene asset address does not resolve against the scene endpoint.");
    }

    private static void ValidateBinding(SceneAccessEnvelopeRequest binding)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(binding.SceneId);

        if (!string.Equals(binding.Affordance.Method, HttpMethod.Post.Method, StringComparison.OrdinalIgnoreCase))
        {
            throw SceneFailures.Invalid(
                $"Scene access-session affordance must declare HTTP method POST (received '{binding.Affordance.Method}').");
        }

        if (binding.Affordance.Href.IsAbsoluteUri &&
            (!HonuaSceneUriSecurity.IsHttpScheme(binding.Affordance.Href.Scheme) ||
             HonuaSceneUriSecurity.HasUserInfo(binding.Affordance.Href)))
        {
            throw SceneFailures.Invalid("Scene access-session affordance href must be an HTTP(S) URI without user-info.");
        }

        if (!binding.EndpointUrl.IsAbsoluteUri ||
            !HonuaSceneUriSecurity.IsHttpScheme(binding.EndpointUrl.Scheme) ||
            HonuaSceneUriSecurity.HasUserInfo(binding.EndpointUrl))
        {
            throw SceneFailures.Invalid("Protected scene endpoint URL must be an absolute HTTP(S) URI without user-info.");
        }
    }

    private HonuaSceneAssetSessionSnapshot BuildSnapshotLocked()
    {
        var effectiveStatus = _status;
        if (!_disposed &&
            effectiveStatus == HonuaSceneAssetSessionStatus.Active &&
            _activeEnvelope is not null &&
            _timeProvider.GetUtcNow() >= _activeEnvelope.ExpiresAt)
        {
            effectiveStatus = HonuaSceneAssetSessionStatus.Expired;
        }

        return new HonuaSceneAssetSessionSnapshot
        {
            SceneId = SceneId,
            Status = effectiveStatus,
            ContractVersion = _activeEnvelope?.ContractVersion,
            TransportKind = _activeEnvelope?.SelectedTransport.Kind,
            AllowedMethods = _activeEnvelope?.AllowedMethods ?? Array.Empty<string>(),
            AssetScopes = _activeEnvelope?.AssetScopes ?? Array.Empty<HonuaSceneAssetScope>(),
            ExpiresAt = _activeEnvelope?.ExpiresAt,
            RefreshAfter = _activeEnvelope?.RefreshAfter,
            RefreshCount = _refreshCount,
            Generation = _generation,
        };
    }

    private void NotifySnapshot(HonuaSceneAssetSessionSnapshot snapshot)
        => _options.OnSnapshotChanged?.Invoke(snapshot);

    private void EnsureNotDisposed()
    {
        lock (_stateLock)
        {
            EnsureNotDisposedLocked();
        }
    }

    private void EnsureNotDisposedLocked()
    {
        if (_disposed)
        {
            throw Disposed();
        }
    }

    private HonuaHttpException Disposed() =>
        SceneFailures.Rejected($"Protected scene asset session for '{SceneId}' has been disposed.");
}
