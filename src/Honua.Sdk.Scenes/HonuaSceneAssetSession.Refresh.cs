// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Scenes;

public sealed partial class HonuaSceneAssetSession
{
    // Assets do not wait longer than this for a new token while the current one still works.
    private static readonly TimeSpan ReplacementWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PauseAfterFailedReplacement = TimeSpan.FromSeconds(30);

    private AccessRefresh? _refresh;
    private DateTimeOffset _nextReplacement;

    private async Task<SceneAccessEnvelopeState> AcquireOrReuseEnvelopeAsync(
        RefreshMode mode,
        int? expectedGeneration,
        CancellationToken cancellationToken)
    {
        var lookup = new RefreshLookup(mode, expectedGeneration);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var turn = TakeTurn(lookup);
            if (turn.Reusable is { } reusable)
            {
                return reusable;
            }

            var refresh = turn.Refresh!;
            if (turn.RefreshingSnapshot is { } snapshot)
            {
                _ = RunAsync(refresh, snapshot);
            }

            try
            {
                var acquired = await refresh.Outcome.WaitAsync(turn.Wait, cancellationToken).ConfigureAwait(false);
                if (turn.IsAnsweredByOutcome(lookup))
                {
                    return acquired;
                }
            }
            catch (TimeoutException)
            {
                PauseReplacement();
            }
            catch (HonuaHttpException) when (!refresh.IsCommitted && MustLookAgain(lookup, turn))
            {
                // The next turn uses the current token or starts the newer refresh.
            }
            finally
            {
                Leave(refresh);
            }
        }
    }

    private RefreshTurn TakeTurn(RefreshLookup lookup)
    {
        lock (_stateLock)
        {
            EnsureNotDisposedLocked();
            var now = _timeProvider.GetUtcNow();
            var working = WorkingEnvelopeAtLocked(now);
            if (working is not null && IsReusable(working, lookup, now))
            {
                return new RefreshTurn(working, null, null, default);
            }

            var wait = lookup.Mode == RefreshMode.Proactive && working is not null ? ReplacementWait : Timeout.InfiniteTimeSpan;
            if (_refresh is { } running)
            {
                running.Waiting++;
                return new RefreshTurn(null, running, null, wait);
            }

            _refresh = new AccessRefresh(_activeEnvelope?.Token, _status) { Waiting = 1 };
            _status = HonuaSceneAssetSessionStatus.Refreshing;
            return new RefreshTurn(null, _refresh, BuildSnapshotLocked(), wait);
        }
    }

    private SceneAccessEnvelopeState? WorkingEnvelopeAtLocked(DateTimeOffset now) => now < _activeEnvelope?.ExpiresAt ? _activeEnvelope : null;

    private bool IsReusable(SceneAccessEnvelopeState current, RefreshLookup lookup, DateTimeOffset now) =>
        lookup.Mode == RefreshMode.Proactive
            ? now < current.RefreshAfter || now < _nextReplacement
            : current.Generation > lookup.ExpectedGeneration;

    private bool MustLookAgain(RefreshLookup lookup, RefreshTurn turn)
    {
        if (!turn.IsAnsweredByOutcome(lookup))
        {
            return true;
        }

        lock (_stateLock)
        {
            return !_disposed && lookup.Mode == RefreshMode.Proactive && WorkingEnvelopeAtLocked(_timeProvider.GetUtcNow()) is not null;
        }
    }

    private void PauseReplacement()
    {
        lock (_stateLock)
        {
            _nextReplacement = _timeProvider.GetUtcNow() + PauseAfterFailedReplacement;
        }
    }

    private async Task RunAsync(AccessRefresh refresh, HonuaSceneAssetSessionSnapshot refreshing)
    {
        var acquisition = AcquireAsync(refresh, refreshing);
        await acquisition.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!acquisition.IsCompletedSuccessfully)
        {
            Fail(refresh, acquisition.Exception?.InnerException ?? new TimeoutException("The access endpoint did not answer in time."));
        }

        refresh.Dispose();
    }

    private async Task AcquireAsync(AccessRefresh refresh, HonuaSceneAssetSessionSnapshot refreshing)
    {
        NotifySnapshot(refreshing);
        var request = new SceneAccessEnvelopeRequest(SceneId, _affordance, EndpointUrl, _timeProvider.GetUtcNow(), _options);
        var acquired = await _acquireEnvelope(request, refresh.CancellationToken).ConfigureAwait(false);
        if (Commit(refresh, acquired) is var (committed, snapshot))
        {
            try
            {
                NotifySnapshot(snapshot);
            }
            catch (OperationCanceledException canceled)
            {
                // A canceled task would look like an endpoint that did not answer.
                throw new InvalidOperationException(canceled.Message, canceled);
            }

            refresh.Complete(committed);
        }
    }

    private bool IsCurrentLocked(AccessRefresh refresh) => !_disposed && ReferenceEquals(_refresh, refresh);

    private (SceneAccessEnvelopeState Committed, HonuaSceneAssetSessionSnapshot Snapshot)? Commit(
        AccessRefresh refresh, SceneAccessEnvelopeState acquired)
    {
        lock (_stateLock)
        {
            if (!IsCurrentLocked(refresh))
            {
                return null;
            }

            _refresh = null;
            refresh.IsCommitted = true;
            _refreshCount++;
            _generation++;
            _nextReplacement = default;
            var committed = acquired with { Generation = _generation };
            _activeEnvelope = committed;
            _status = HonuaSceneAssetSessionStatus.Active;
            return (committed, BuildSnapshotLocked());
        }
    }

    private void Fail(AccessRefresh refresh, Exception error)
    {
        try
        {
            if (RecordFailure(refresh, error) is { } snapshot)
            {
                NotifySnapshot(snapshot);
            }
        }
        finally
        {
            var context = refresh.IsCommitted
                ? "The snapshot callback failed after the scene access was renewed"
                : "Scene access envelope acquisition failed";
            refresh.Fail(SceneFailures.Scrub(error, refresh.PreviousToken, context));
        }
    }

    private HonuaSceneAssetSessionSnapshot? RecordFailure(AccessRefresh refresh, Exception error)
    {
        lock (_stateLock)
        {
            if (!IsCurrentLocked(refresh))
            {
                return null;
            }

            _refresh = null;
            var now = _timeProvider.GetUtcNow();
            if (error is HonuaHttpException { IsAuthFailure: true })
            {
                _activeEnvelope = null;
            }
            else
            {
                _nextReplacement = now + PauseAfterFailedReplacement;
            }

            _status = WorkingEnvelopeAtLocked(now) is not null
                ? HonuaSceneAssetSessionStatus.Active
                : HonuaSceneAssetSessionStatus.Expired;
            return BuildSnapshotLocked();
        }
    }

    // Nobody needs the token any more once the last caller has given up.
    private void Leave(AccessRefresh refresh)
    {
        HonuaSceneAssetSessionSnapshot snapshot;
        lock (_stateLock)
        {
            refresh.Waiting--;
            if (refresh.Waiting > 0 || !IsCurrentLocked(refresh))
            {
                return;
            }

            _refresh = null;
            _status = refresh.StatusBefore;
            snapshot = BuildSnapshotLocked();
        }

        refresh.Cancel();
        NotifySnapshot(snapshot);
    }

    private enum RefreshMode
    {
        Proactive,
        Forced,
    }

    private readonly record struct RefreshLookup(RefreshMode Mode, int? ExpectedGeneration);

    private readonly record struct RefreshTurn(
        SceneAccessEnvelopeState? Reusable,
        AccessRefresh? Refresh,
        HonuaSceneAssetSessionSnapshot? RefreshingSnapshot,
        TimeSpan Wait)
    {
        // An explicit refresh asks for a token that is newer than any refresh already under way.
        public bool IsAnsweredByOutcome(RefreshLookup lookup) =>
            RefreshingSnapshot is not null || lookup.Mode == RefreshMode.Proactive || lookup.ExpectedGeneration is not null;
    }

    // One acquisition that every waiting caller shares.
    private sealed class AccessRefresh(string? previousToken, HonuaSceneAssetSessionStatus statusBefore)
        : IDisposable
    {
        private readonly TaskCompletionSource<SceneAccessEnvelopeState> _outcome =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly CancellationTokenSource _cancellation = new();

        public string? PreviousToken => previousToken;

        public HonuaSceneAssetSessionStatus StatusBefore => statusBefore;

        public int Waiting { get; set; }

        public bool IsCommitted { get; set; }

        public Task<SceneAccessEnvelopeState> Outcome => _outcome.Task;

        public CancellationToken CancellationToken => _cancellation.Token;

        public void Complete(SceneAccessEnvelopeState envelope) => _outcome.TrySetResult(envelope);

        public void Fail(Exception error)
        {
            _outcome.TrySetException(error);
            _ = _outcome.Task.Exception;
        }

        public void Cancel()
        {
            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The access request has already ended.
            }
        }

        public void Dispose() => _cancellation.Dispose();
    }
}
