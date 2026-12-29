// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

// Matches heartbeat replies, which carry no request ID, to the callers waiting for one.
internal sealed class FeatureStreamHeartbeatRequests(TimeSpan timeout, TimeProvider clock)
{
    private readonly List<TaskCompletionSource<FeatureStreamHeartbeat>> _waiters = [];

    public async Task<FeatureStreamHeartbeat> RequestAsync(Func<CancellationToken, Task> sendPing, CancellationToken cancellationToken)
    {
        var waiter = new TaskCompletionSource<FeatureStreamHeartbeat>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_waiters)
        {
            _waiters.Add(waiter);
        }

        using var timeLimit = new CancellationTokenSource(timeout, clock);
        using var limits = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeLimit.Token);
        using var giveUp = limits.Token.Register(() => waiter.TrySetCanceled(CancellationToken.None));

        try
        {
            await sendPing(limits.Token).ConfigureAwait(false);
            return await waiter.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HonuaFeatureStreamException(
                "Timed out waiting for a feature stream heartbeat acknowledgment.",
                "heartbeat-timeout");
        }
        finally
        {
            lock (_waiters)
            {
                _waiters.Remove(waiter);
            }
        }
    }

    // A waiter that already gave up refuses the reply, so it goes to the next one.
    public void Answer(FeatureStreamHeartbeat heartbeat)
    {
        lock (_waiters)
        {
            _waiters.RemoveRange(0, _waiters.FindIndex(waiter => waiter.TrySetResult(heartbeat)) + 1);
        }
    }

    public void Fail(Exception error)
    {
        lock (_waiters)
        {
            _waiters.ForEach(waiter => waiter.TrySetException(error));
            _waiters.Clear();
        }
    }
}
