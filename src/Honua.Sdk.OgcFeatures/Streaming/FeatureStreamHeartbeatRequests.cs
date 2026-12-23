// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

// Matches heartbeat replies, which carry no request ID, to the callers waiting for one.
internal sealed class FeatureStreamHeartbeatRequests(TimeSpan timeout)
{
    private readonly ConcurrentQueue<TaskCompletionSource<FeatureStreamHeartbeat>> _waiters = new();

    public async Task<FeatureStreamHeartbeat> RequestAsync(Func<CancellationToken, Task> sendPing, CancellationToken cancellationToken)
    {
        var waiter = new TaskCompletionSource<FeatureStreamHeartbeat>(TaskCreationOptions.RunContinuationsAsynchronously);
        _waiters.Enqueue(waiter);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var giveUp = timeoutCts.Token.Register(() => waiter.TrySetCanceled(CancellationToken.None));
        timeoutCts.CancelAfter(timeout);

        try
        {
            await sendPing(timeoutCts.Token).ConfigureAwait(false);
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
            waiter.TrySetCanceled(CancellationToken.None);
        }
    }

    // A waiter that already gave up refuses the reply, so it goes to the next one.
    public void Answer(FeatureStreamHeartbeat heartbeat)
    {
        while (_waiters.TryDequeue(out var waiter) && !waiter.TrySetResult(heartbeat))
        {
        }
    }

    public void Fail(Exception error)
    {
        while (_waiters.TryDequeue(out var waiter))
        {
            waiter.TrySetException(error);
        }
    }
}
