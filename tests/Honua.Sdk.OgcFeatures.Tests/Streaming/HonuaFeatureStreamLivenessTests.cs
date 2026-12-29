// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using static Honua.Sdk.OgcFeatures.Tests.Streaming.FeatureStreamTestSupport;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamLivenessTests
{
    private readonly ManualClock _clock = new();

    [Fact]
    public async Task SilentServer_FailsTheSessionWhenTheHeartbeatTimeoutIsOver()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var client = CreateClient(() => socket, reconnectAttempts: 0, _clock);
        await OpenAsync(client, reconnect: false);
        await PassAsync(HeartbeatTimeout - TimeSpan.FromMilliseconds(1));
        await _clock.TimersSetAsync(1);
        Assert.Equal(WebSocketState.Open, socket.State);

        _clock.AdvanceToNextTimer();
        var failure = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() => CollectAsync(client, [], 1));

        Assert.Equal("heartbeat-timeout", failure.ErrorCode);
        await UntilAsync(() => socket.State == WebSocketState.Aborted);
    }

    [Fact]
    public async Task QuietServerThatAnswersPings_StaysConnected()
    {
        using var pings = new SemaphoreSlim(0);
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsPing(message))
            {
                self.EnqueueText(Heartbeat);
                pings.Release();
            }
        });
        await using var client = CreateClient(() => socket, clock: _clock);
        await OpenAsync(client, reconnect: false);
        var opened = _clock.GetTimestamp();

        while (_clock.GetElapsedTime(opened) < HeartbeatTimeout * 3)
        {
            await _clock.TimersSetAsync(1);
            _clock.AdvanceToNextTimer();
            Assert.True(await pings.WaitAsync(TestLimit));
            await DrainedAsync(socket);
        }

        Assert.Equal(WebSocketState.Open, socket.State);
    }

    [Fact]
    public async Task ReaderThatFallsBehindInWaitMode_DoesNotCountAsServerSilence()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = _clock }, CancellationToken.None);
        var buffer = session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));
        EnqueueChanges(socket, 1, 4);
        await UntilAsync(() => session.Progress.UnreadCount == 3);
        session.StartHeartbeats(interval: null);

        for (var step = 0; step < 3; step++)
        {
            await PassAsync(HeartbeatTimeout);
        }

        await _clock.TimersSetAsync(1);
        Assert.True(session.IsHealthy);

        var received = await buffer.DrainAsync(CancellationToken.None).Take(4).ToListAsync().AsTask().WaitAsync(TestLimit);

        Assert.Equal([1, 2, 3, 4], received.Select(step => step.Event?.SequenceNumber));
    }

    [Fact]
    public async Task DeliveryThatWaitsForTheReader_PausesTheSilenceLimitUntilItEnds()
    {
        var monitor = new FeatureStreamLivenessMonitor(HeartbeatTimeout, _clock);
        var reader = new TaskCompletionSource();
        var delivery = monitor.PauseWhileAsync(() => reader.Task);
        var silence = monitor.WaitForSilenceAsync(pingInterval: null, () => Task.CompletedTask, CancellationToken.None);

        for (var step = 0; step < 6; step++)
        {
            await PassAsync(HeartbeatTimeout);
        }

        await _clock.TimersSetAsync(1);
        Assert.False(silence.IsCompleted);

        reader.SetResult();
        await delivery;
        _clock.Advance(HeartbeatTimeout);
        await silence.WaitAsync(TestLimit);
    }

    [Fact]
    public async Task DisposeDuringAHeartbeatRequest_ClosesTheSocketAfterIt()
    {
        var pinging = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pingSent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var socket = new FakeFeatureStreamWebSocket((message, _) =>
        {
            if (!IsPing(message))
            {
                return Task.CompletedTask;
            }

            pinging.TrySetResult();
            return pingSent.Task;
        });
        socket.EnqueueText(ConnectedFrame(cursor: null));
        var client = CreateClient(() => socket, clock: _clock);
        await client.ConnectAsync(new FeatureStreamConnectRequest());
        await _clock.TimersSetAsync(1);
        _clock.AdvanceToNextTimer();
        await pinging.Task.WaitAsync(TestLimit);

        var disposal = client.DisposeAsync().AsTask();
        await _clock.TimerSetAsync(FeatureStreamConnectionSession.CloseTimeout);
        pingSent.SetResult();
        await disposal.WaitAsync(TestLimit);

        Assert.Equal(WebSocketCloseStatus.NormalClosure, socket.CloseStatus);
    }

    [Fact]
    public async Task OneMissedHeartbeatReply_LeavesTheNextHeartbeatWorking()
    {
        var answersHeartbeats = false;
        using var pings = new SemaphoreSlim(0);
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsPing(message))
            {
                self.EnqueueText(answersHeartbeats ? Heartbeat : """{"type":"other"}""");
                pings.Release();
            }
        });
        await using var client = CreateClient(() => socket, clock: _clock);
        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest { HeartbeatInterval = HeartbeatTimeout / 6 });
        var request = new FeatureStreamHeartbeatRequest { ConnectionId = connection.ConnectionId };
        await _clock.TimersSetAsync(1);

        var unanswered = client.HeartbeatAsync(request);
        Assert.True(await pings.WaitAsync(TestLimit));
        await DrainedAsync(socket);
        _clock.AdvanceToNextTimer();
        Assert.True(await pings.WaitAsync(TestLimit));
        await DrainedAsync(socket);
        _clock.AdvanceToNextTimer();
        var missed = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() => unanswered);
        answersHeartbeats = true;
        var answered = await client.HeartbeatAsync(request);

        Assert.Equal("heartbeat-timeout", missed.ErrorCode);
        Assert.Equal(connection.ConnectionId, answered.ConnectionId);
    }

    private async Task PassAsync(TimeSpan elapsed)
    {
        await _clock.TimersSetAsync(1);
        _clock.Advance(elapsed);
    }
}
