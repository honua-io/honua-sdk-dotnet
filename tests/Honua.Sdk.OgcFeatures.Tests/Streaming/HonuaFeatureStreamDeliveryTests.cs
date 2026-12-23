// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using static Honua.Sdk.OgcFeatures.Tests.Streaming.FeatureStreamTestSupport;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamDeliveryTests
{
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
}
