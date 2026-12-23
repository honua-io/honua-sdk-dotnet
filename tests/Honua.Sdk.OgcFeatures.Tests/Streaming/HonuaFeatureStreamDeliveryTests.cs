// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamDeliveryTests
{
    private const string SubscriptionId = "sub-1";
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EventsSentBeforeTheCallerAttaches_AreAllDelivered(bool reconnect)
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message) && self.SentMessages.Count(IsSubscribe) == 1)
            {
                EnqueueChanges(self, 1, 3);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, reconnect);
        await DrainedAsync(socket);

        var received = await TakeAsync(client, 3);

        Assert.Equal([1, 2, 3], received.Select(change => change.SequenceNumber));
        Assert.Single(socket.SentMessages, IsSubscribe);
    }

    [Fact]
    public async Task EventsReceivedBeforeTheConnectionDrops_AreDeliveredAndTheStreamResumesAfterThem()
    {
        var resumed = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 3, 1);
            }
        });
        var dropped = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 2);
                self.EnqueueError(new WebSocketException("dropped"));
            }
        });
        var sockets = new Queue<FakeFeatureStreamWebSocket>([dropped, resumed]);
        await using var client = CreateClient(sockets.Dequeue);
        await OpenAsync(client, reconnect: false);
        await UntilAsync(() => dropped.State == WebSocketState.Aborted);

        var received = await TakeAsync(client, 3);

        Assert.Equal([1, 2, 3], received.Select(change => change.SequenceNumber));
        Assert.Contains("features:2", Assert.Single(resumed.SentMessages, IsSubscribe), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConnectionDroppedBeforeAnyEvent_ResumesFromWhereTheConnectionStarted()
    {
        var resumed = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 1);
            }
        });
        var dropped = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                self.EnqueueError(new WebSocketException("dropped"));
            }
        }, cursor: 41);
        var sockets = new Queue<FakeFeatureStreamWebSocket>([dropped, resumed]);
        await using var client = CreateClient(sockets.Dequeue);

        await TakeAsync(client, 1);

        Assert.Contains("features:41", Assert.Single(resumed.SentMessages, IsSubscribe), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reject_FailsTheSubscriptionWhenItsBufferIsFull()
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 3);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, Buffer(FeatureStreamBackpressureMode.Reject));
        await DrainedAsync(socket);

        var received = new List<FeatureStreamEvent>();
        var failure = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() => CollectAsync(client, received, 3));

        Assert.Equal([1, 2], received.Select(change => change.SequenceNumber));
        Assert.Equal(("buffer-overflow", SubscriptionId), (failure.ErrorCode, failure.SubscriptionId));
    }

    [Theory]
    [InlineData(FeatureStreamBackpressureMode.DropOldest, new long[] { 4, 5 })]
    [InlineData(FeatureStreamBackpressureMode.DropNewest, new long[] { 1, 2 })]
    public async Task DroppingModes_ReportHowManyEventsWereDropped(FeatureStreamBackpressureMode mode, long[] kept)
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 5);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, Buffer(mode));
        await DrainedAsync(socket);

        var received = await TakeAsync(client, 2);

        Assert.Equal(kept, received.Select(change => change.SequenceNumber!.Value));
        Assert.Equal([3, 0], received.Select(change => change.DroppedEventCount));
    }

    [Theory]
    [InlineData(FeatureStreamBackpressureMode.Reject)]
    [InlineData(FeatureStreamBackpressureMode.DropOldest)]
    [InlineData(FeatureStreamBackpressureMode.DropNewest)]
    public async Task HeartbeatIntoAFullBuffer_CostsNoEvent(FeatureStreamBackpressureMode mode)
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 2);
                self.EnqueueText(Heartbeat);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, Buffer(mode));
        await DrainedAsync(socket);

        var received = await TakeAsync(client, 2);

        Assert.Equal([1, 2], received.Select(change => change.SequenceNumber));
        Assert.All(received, change => Assert.Equal(0, change.DroppedEventCount));
    }

    [Theory]
    [InlineData(FeatureStreamBackpressureMode.Reject)]
    [InlineData(FeatureStreamBackpressureMode.DropOldest)]
    [InlineData(FeatureStreamBackpressureMode.DropNewest)]
    public async Task BufferedHeartbeats_GiveWayToEvents(FeatureStreamBackpressureMode mode)
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                EnqueueChanges(self, 1, 1);
                self.EnqueueText(Heartbeat);
                EnqueueChanges(self, 2, 1);
            }
        });
        await using var client = CreateClient(() => socket);
        await OpenAsync(client, Buffer(mode));
        await DrainedAsync(socket);

        var received = await TakeAsync(client, 2);

        Assert.Equal([(1, 0), (2, 0)], received.Select(change => (change.SequenceNumber!.Value, change.DroppedEventCount)));
    }

    [Fact]
    public async Task Reconnect_ResumesItsSubscriptionsFromTheGivenToken()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var client = CreateClient(() => socket);

        await client.ReconnectAsync(new FeatureStreamReconnectRequest
        {
            ConnectionId = "previous",
            ResumeToken = "features:50",
            Subscriptions = [Subscription],
        });

        Assert.Contains("features:50", Assert.Single(socket.SentMessages, IsSubscribe), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubscriptionThatCouldNotBeSentOnConnect_IsSentWhenTheCallerSubscribes()
    {
        var refusals = 1;
        var socket = ConnectedSocket((message, self) =>
        {
            if (!IsSubscribe(message))
            {
                return;
            }

            if (refusals-- > 0)
            {
                throw new IOException("not sent");
            }

            EnqueueChanges(self, 1, 1);
        });
        await using var client = CreateClient(() => socket);
        await Assert.ThrowsAsync<IOException>(() => OpenAsync(client, reconnect: false));

        Assert.Equal(1, Assert.Single(await TakeAsync(client, 1)).SequenceNumber);
    }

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

    private const string Heartbeat = """{"type":"heartbeat","timestamp":"2026-05-01T12:00:00Z"}""";

    private static readonly FeatureStreamSubscribeRequest Subscription = new()
    {
        SubscriptionId = SubscriptionId,
        Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
    };

    private static FeatureStreamBackpressureOptions Buffer(FeatureStreamBackpressureMode mode) => new() { Capacity = 2, Mode = mode };

    private static bool IsSubscribe(string message) => message.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal);

    private static bool IsPing(string message) => message.Contains("\"type\":\"ping\"", StringComparison.Ordinal);

    private static Task OpenAsync(HonuaFeatureStreamClient client, bool reconnect)
        => reconnect
            ? client.ReconnectAsync(new FeatureStreamReconnectRequest { ConnectionId = "previous", Subscriptions = [Subscription] })
            : client.ConnectAsync(new FeatureStreamConnectRequest { Subscriptions = [Subscription] });

    private static Task OpenAsync(HonuaFeatureStreamClient client, FeatureStreamBackpressureOptions backpressure)
        => client.ConnectAsync(new FeatureStreamConnectRequest { Subscriptions = [Subscription], Backpressure = backpressure });

    private static async Task<List<FeatureStreamEvent>> TakeAsync(HonuaFeatureStreamClient client, int count)
    {
        var received = new List<FeatureStreamEvent>();
        await CollectAsync(client, received, count);
        return received;
    }

    private static async Task CollectAsync(HonuaFeatureStreamClient client, List<FeatureStreamEvent> received, int count)
    {
        using var limit = new CancellationTokenSource(TestLimit);
        await foreach (var item in client.SubscribeAsync(Subscription, limit.Token))
        {
            if (item.Kind != FeatureStreamEventKind.Heartbeat)
            {
                received.Add(item);
            }

            if (received.Count == count)
            {
                return;
            }
        }
    }

    private static async Task DrainedAsync(FakeFeatureStreamWebSocket socket)
    {
        await UntilAsync(() => socket.PendingFrames == 0);
        await Task.Delay(50);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(TestLimit);
        while (!condition())
        {
            await Task.Delay(5, limit.Token);
        }
    }

    private static void EnqueueChanges(FakeFeatureStreamWebSocket socket, int first, int count)
    {
        foreach (var sequence in Enumerable.Range(first, count))
        {
            socket.EnqueueText($$"""{"type":"feature-change","eventId":"e-{{sequence}}","cursor":{{sequence}},"resumeCursor":"features:{{sequence}}","sequence":{{sequence}},"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":0,"featureId":"{{sequence}}","objectId":{{sequence}},"operation":"insert","subscriptionId":"{{SubscriptionId}}"}""");
        }
    }

    private static FakeFeatureStreamWebSocket ConnectedSocket(Action<string, FakeFeatureStreamWebSocket> onMessage, int? cursor = null)
    {
        var socket = new FakeFeatureStreamWebSocket((message, self) =>
        {
            onMessage(message, self);
            return Task.CompletedTask;
        });
        socket.EnqueueText(ConnectedFrame(cursor));
        return socket;
    }

    private static string ConnectedFrame(int? cursor)
        => $$"""{"type":"status","status":"connected","sessionId":"{{Guid.NewGuid()}}","timestamp":"2026-05-01T12:00:00Z","cursor":{{cursor?.ToString(CultureInfo.InvariantCulture) ?? "null"}}}""";

    private static HonuaFeatureStreamClient CreateClient(Func<FakeFeatureStreamWebSocket> nextSocket, int reconnectAttempts = 1)
        => new(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/"),
                HeartbeatTimeout = HeartbeatTimeout,
                ReconnectBaseDelay = TimeSpan.Zero,
                MaxReconnectAttempts = reconnectAttempts,
            },
            (_, _, _) => Task.FromResult<WebSocket>(nextSocket()));
}
