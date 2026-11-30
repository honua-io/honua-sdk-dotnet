// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Scenes.Exceptions;

namespace Honua.Sdk.Scenes;

public sealed partial class HonuaSceneAssetSession
{
    private async Task<SceneAccessEnvelopeState> AcquireOrReuseEnvelopeAsync(
        RefreshMode mode,
        int? expectedGeneration,
        CancellationToken cancellationToken)
    {
        EnsureNotDisposed();
        cancellationToken.ThrowIfCancellationRequested();

        var now = _timeProvider.GetUtcNow();
        if (mode == RefreshMode.Proactive && TryGetFreshEnvelope(now) is { } cached)
        {
            return cached;
        }

        await WaitForRefreshSlotAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            EnsureNotDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            now = _timeProvider.GetUtcNow();
            var lookup = LookupReusableEnvelopeUnderLock(new RefreshLookup(mode, expectedGeneration, now));
            if (lookup.Reusable is not null)
            {
                return lookup.Reusable;
            }

            NotifySnapshot(lookup.RefreshingSnapshot!);
            return await ExecuteEnvelopeAcquisitionAsync(mode, lookup.Previous, now, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ReleaseRefreshSlot();
        }
    }

    private async Task<SceneAccessEnvelopeState> ExecuteEnvelopeAcquisitionAsync(
        RefreshMode mode,
        SceneAccessEnvelopeState? previousEnvelope,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = new SceneAccessEnvelopeRequest(SceneId, _affordance, EndpointUrl, now, _options);
            var acquired = await _acquireEnvelope(request, cancellationToken).ConfigureAwait(false);
            var (committed, snapshot) = CommitAcquiredEnvelope(acquired);
            NotifySnapshot(snapshot);
            return committed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var fallback = HandleAcquisitionFailure(ex, mode, previousEnvelope);
            if (fallback is not null)
            {
                return fallback;
            }

            throw CreateScrubbedAcquisitionException(ex, previousEnvelope?.Token);
        }
    }

    private (SceneAccessEnvelopeState Committed, HonuaSceneAssetSessionSnapshot Snapshot) CommitAcquiredEnvelope(
        SceneAccessEnvelopeState acquired)
    {
        lock (_stateLock)
        {
            EnsureNotDisposedLocked();
            _refreshCount++;
            _generation++;
            var committed = acquired with { Generation = _generation };
            _activeEnvelope = committed;
            _status = HonuaSceneAssetSessionStatus.Active;
            return (committed, BuildSnapshotLocked());
        }
    }

    private SceneAccessEnvelopeState? HandleAcquisitionFailure(
        Exception ex,
        RefreshMode mode,
        SceneAccessEnvelopeState? previousEnvelope)
    {
        var failureKind = ClassifyAcquisitionFailure(ex, mode);
        HonuaSceneAssetSessionSnapshot? snapshot = null;
        SceneAccessEnvelopeState? fallback = null;

        lock (_stateLock)
        {
            if (!_disposed)
            {
                fallback = UpdateFailureStateLocked(failureKind, previousEnvelope);
                snapshot = BuildSnapshotLocked();
            }
        }

        if (snapshot is not null)
        {
            NotifySnapshot(snapshot);
        }

        return fallback;
    }

    private static AcquisitionFailureKind ClassifyAcquisitionFailure(Exception ex, RefreshMode mode)
    {
        var statusCode = ex is HonuaSceneException sceneEx ? (HttpStatusCode?)sceneEx.StatusCode : null;
        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return AcquisitionFailureKind.AuthDenied;
        }

        var isTransient = ex is HttpRequestException or HonuaTransportException or TimeoutException ||
            statusCode == HttpStatusCode.TooManyRequests ||
            (statusCode.HasValue && (int)statusCode.Value >= ServerErrorStatusThreshold);

        return isTransient && mode == RefreshMode.Proactive
            ? AcquisitionFailureKind.TransientProactive
            : AcquisitionFailureKind.Other;
    }

    private SceneAccessEnvelopeState? UpdateFailureStateLocked(
        AcquisitionFailureKind failureKind,
        SceneAccessEnvelopeState? previousEnvelope)
    {
        if (failureKind == AcquisitionFailureKind.AuthDenied)
        {
            _activeEnvelope = null;
            _status = HonuaSceneAssetSessionStatus.Expired;
            return null;
        }

        var utcNow = _timeProvider.GetUtcNow();
        if (failureKind == AcquisitionFailureKind.TransientProactive &&
            previousEnvelope is not null &&
            utcNow < previousEnvelope.ExpiresAt)
        {
            _activeEnvelope = previousEnvelope;
            _status = HonuaSceneAssetSessionStatus.Active;
            return previousEnvelope;
        }

        _status = _activeEnvelope is not null && utcNow < _activeEnvelope.ExpiresAt
            ? HonuaSceneAssetSessionStatus.Active
            : HonuaSceneAssetSessionStatus.Expired;
        return null;
    }

    private static HonuaSceneException CreateScrubbedAcquisitionException(Exception ex, string? secretToken)
    {
        if (ex is HonuaSceneException sceneEx)
        {
            var message = HonuaSceneUriSecurity.ScrubSecret(sceneEx.Message, secretToken)
                ?? "Scene access envelope acquisition failed.";
            var body = HonuaSceneUriSecurity.ScrubSecret(sceneEx.ResponseBody, secretToken);
            var scrubbedException = new HonuaSceneException(sceneEx.StatusCode, message, body);
            return sceneEx.FailureReceipt is { } receipt
                ? scrubbedException.WithFailureReceipt(HonuaSceneUriSecurity.ScrubReceipt(receipt, secretToken))
                : scrubbedException;
        }

        var scrubbed = HonuaSceneUriSecurity.ScrubSecret(ex.Message, secretToken);
        var wrapped = new HonuaSceneException($"Scene access envelope acquisition failed: {scrubbed}");
        return ex is HonuaException { FailureReceipt: { } innerReceipt }
            ? wrapped.WithFailureReceipt(HonuaSceneUriSecurity.ScrubReceipt(innerReceipt, secretToken))
            : wrapped;
    }

    private SceneAccessEnvelopeState? TryGetFreshEnvelope(DateTimeOffset now)
    {
        lock (_stateLock)
        {
            return _activeEnvelope is not null && now < _activeEnvelope.RefreshAfter && now < _activeEnvelope.ExpiresAt
                ? _activeEnvelope
                : null;
        }
    }

    private RefreshLookupResult LookupReusableEnvelopeUnderLock(RefreshLookup lookup)
    {
        lock (_stateLock)
        {
            var previous = _activeEnvelope;
            if (IsGenerationAlreadyAdvanced(previous, lookup) || IsProactiveEnvelopeStillFresh(previous, lookup))
            {
                return new RefreshLookupResult(previous, previous, null);
            }

            _status = HonuaSceneAssetSessionStatus.Refreshing;
            return new RefreshLookupResult(null, previous, BuildSnapshotLocked());
        }
    }

    private static bool IsGenerationAlreadyAdvanced(SceneAccessEnvelopeState? previous, RefreshLookup lookup)
        => lookup.ExpectedGeneration.HasValue &&
            previous is not null &&
            previous.Generation > lookup.ExpectedGeneration.Value &&
            lookup.Now < previous.ExpiresAt;

    private static bool IsProactiveEnvelopeStillFresh(SceneAccessEnvelopeState? previous, RefreshLookup lookup)
        => lookup.Mode == RefreshMode.Proactive &&
            previous is not null &&
            lookup.Now < previous.RefreshAfter &&
            lookup.Now < previous.ExpiresAt;

    private async Task WaitForRefreshSlotAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            throw new HonuaSceneException($"Protected scene asset session for '{SceneId}' has been disposed.");
        }
    }

    private void ReleaseRefreshSlot()
    {
        lock (_stateLock)
        {
            if (!_disposed)
            {
                _refreshLock.Release();
            }
        }
    }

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
            throw new HonuaSceneException("Scene asset request must specify a RequestUri.");
        }

        if (requestUri.IsAbsoluteUri)
        {
            return requestUri;
        }

        return Uri.TryCreate(EndpointUrl, requestUri, out var resolved)
            ? resolved
            : throw new HonuaSceneException($"Unable to resolve relative scene asset URI '{requestUri}'.");
    }

    private static void ValidateBinding(SceneAccessEnvelopeRequest binding)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(binding.SceneId);

        if (!string.Equals(binding.Affordance.Method, HttpMethod.Post.Method, StringComparison.OrdinalIgnoreCase))
        {
            throw new HonuaSceneException(
                $"Scene access-session affordance must declare HTTP method POST (received '{binding.Affordance.Method}').");
        }

        if (binding.Affordance.Href.IsAbsoluteUri &&
            (!HonuaSceneUriSecurity.IsHttpScheme(binding.Affordance.Href.Scheme) ||
             HonuaSceneUriSecurity.HasUserInfo(binding.Affordance.Href)))
        {
            throw new HonuaSceneException("Scene access-session affordance href must be an HTTP(S) URI without user-info.");
        }

        if (!binding.EndpointUrl.IsAbsoluteUri ||
            !HonuaSceneUriSecurity.IsHttpScheme(binding.EndpointUrl.Scheme) ||
            HonuaSceneUriSecurity.HasUserInfo(binding.EndpointUrl))
        {
            throw new HonuaSceneException("Protected scene endpoint URL must be an absolute HTTP(S) URI without user-info.");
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
            throw new HonuaSceneException($"Protected scene asset session for '{SceneId}' has been disposed.");
        }
    }

    private enum RefreshMode
    {
        Proactive,
        Forced,
    }

    private enum AcquisitionFailureKind
    {
        AuthDenied,
        TransientProactive,
        Other,
    }

    private readonly record struct RefreshLookup(RefreshMode Mode, int? ExpectedGeneration, DateTimeOffset Now);

    private readonly record struct RefreshLookupResult(
        SceneAccessEnvelopeState? Reusable,
        SceneAccessEnvelopeState? Previous,
        HonuaSceneAssetSessionSnapshot? RefreshingSnapshot);
}
