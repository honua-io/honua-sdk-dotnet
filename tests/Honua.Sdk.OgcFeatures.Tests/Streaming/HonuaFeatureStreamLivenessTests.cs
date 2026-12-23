// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using static Honua.Sdk.OgcFeatures.Tests.Streaming.FeatureStreamTestSupport;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamLivenessTests
{
    [Fact]
    public async Task SilentServer_FailsTheSessionWithinTheHeartbeatTimeout()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var client = CreateClient(() => socket, reconnectAttempts: 0);
        await OpenAsync(client, reconnect: false);

        var failure = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() => CollectAsync(client, [], 1));

        Assert.Equal("heartbeat-timeout", failure.ErrorCode);
        Assert.NotEqual(WebSocketState.Open, socket.State);
    }

    [Fact]
    public async Task QuietServerThatAnswersPings_StaysConnected()
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsPing(message))
            {
                self.EnqueueText(Heartbeat);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, reconnect: false);

        await Task.Delay(HeartbeatTimeout * 3);

        Assert.Equal(WebSocketState.Open, socket.State);
    }

    [Fact]
    public async Task ReaderThatFallsBehindInWaitMode_DoesNotCountAsServerSilence()
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 4);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, Buffer(FeatureStreamBackpressureMode.Wait));

        await Task.Delay(HeartbeatTimeout * 3);
        var received = await TakeAsync(client, 4);

        Assert.Equal([1, 2, 3, 4], received.Select(change => change.SequenceNumber));
    }

    [Fact]
    public async Task DisposeDuringAHeartbeatRequest_ClosesTheSocketAfterIt()
    {
        var pinging = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var socket = new FakeFeatureStreamWebSocket(async (message, _) =>
        {
            if (IsPing(message))
            {
                pinging.TrySetResult();
                await Task.Delay(100);
            }
        });
        socket.EnqueueText(ConnectedFrame(cursor: null));
        var client = CreateClient(() => socket);
        await client.ConnectAsync(new FeatureStreamConnectRequest());
        await pinging.Task;

        await client.DisposeAsync();

        Assert.Equal(WebSocketCloseStatus.NormalClosure, socket.CloseStatus);
    }

    [Fact]
    public async Task OneMissedHeartbeatReply_LeavesTheNextHeartbeatWorking()
    {
        var answersHeartbeats = false;
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsPing(message))
            {
                self.EnqueueText(answersHeartbeats ? Heartbeat : """{"type":"other"}""");
            }
        });
        await using var client = CreateClient(() => socket);
        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest { HeartbeatInterval = HeartbeatTimeout / 6 });
        var request = new FeatureStreamHeartbeatRequest { ConnectionId = connection.ConnectionId };

        var missed = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() => client.HeartbeatAsync(request));
        answersHeartbeats = true;
        var answered = await client.HeartbeatAsync(request);

        Assert.Equal("heartbeat-timeout", missed.ErrorCode);
        Assert.Equal(connection.ConnectionId, answered.ConnectionId);
    }
}
