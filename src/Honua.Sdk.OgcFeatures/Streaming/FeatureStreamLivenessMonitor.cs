// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;

namespace Honua.Sdk.OgcFeatures.Streaming;

/// Asks a quiet server for a sign of life and reports when none arrives within the timeout.
internal sealed class FeatureStreamLivenessMonitor(TimeSpan timeout)
{
    private long _lastActivity = Stopwatch.GetTimestamp();
    private int _delivering;

    public void DataReceived() => Interlocked.Exchange(ref _lastActivity, Stopwatch.GetTimestamp());

    // Delivery can wait for our own reader, which says nothing about the server.
    public async Task PauseWhileAsync(Func<Task> deliver)
    {
        Volatile.Write(ref _delivering, 1);
        try
        {
            await deliver().ConfigureAwait(false);
        }
        finally
        {
            DataReceived();
            Volatile.Write(ref _delivering, 0);
        }
    }

    public async Task WaitForSilenceAsync(TimeSpan? pingInterval, Func<Task> sendPing, CancellationToken cancellationToken)
    {
        var pingAfter = pingInterval is { } interval && interval > TimeSpan.Zero && interval < timeout ? interval : timeout / 2;
        var pingedAt = 0L;
        while (true)
        {
            var activity = Volatile.Read(ref _delivering) == 1 ? Stopwatch.GetTimestamp() : Interlocked.Read(ref _lastActivity);
            var silence = Stopwatch.GetElapsedTime(activity);
            if (silence >= timeout)
            {
                return;
            }

            if (silence >= pingAfter && pingedAt != activity)
            {
                pingedAt = activity;
                _ = sendPing();
            }

            var nextCheck = (silence < pingAfter ? pingAfter : timeout) - silence;
            await Task.Delay(nextCheck + TimeSpan.FromMilliseconds(1), cancellationToken).ConfigureAwait(false);
        }
    }
}
