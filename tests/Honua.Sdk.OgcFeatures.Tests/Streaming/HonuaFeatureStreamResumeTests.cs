// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using static Honua.Sdk.OgcFeatures.Tests.Streaming.FeatureStreamTestSupport;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamResumeTests
{
    private const string SubscribedAt50 = """{"type":"status","status":"subscribed","timestamp":"2026-05-01T12:00:00Z","subscriptionId":"sub-1","cursor":50}""";

    [Fact]
    public async Task ServerThatCountsFromOneAfterAReconnect_LosesNoChangeToTheDuplicateFilter()
    {
        var sockets = new Queue<FakeFeatureStreamWebSocket>(
        [
            SocketThatSends(self =>
            {
                self.EnqueueText(Change(cursor: 41, sequence: 1));
                self.EnqueueText(Change(cursor: 42, sequence: 2));
                self.EnqueueError(new WebSocketException("dropped"));
            }),
            SocketThatSends(self => self.EnqueueText(Change(cursor: 43, sequence: 1))),
        ]);
        await using var client = CreateClient(sockets.Dequeue);
        var duplicateFilter = new FeatureStreamEventProcessor();

        var received = await TakeAsync(client, 3);

        Assert.All(received, change => Assert.Equal(FeatureStreamEventDecision.Accepted, duplicateFilter.Process(change).Decision));
        Assert.Equal([41, 42, 43], received.Select(change => change.SequenceNumber));
        Assert.Equal(["ev-41", "ev-42", "ev-43"], received.Select(change => change.EventId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoredSequence_StartsANewSubscriptionAfterItsEvent(bool byToken)
    {
        await using var client = CreateClient(() => SocketThatSends(self => self.EnqueueText(Change(cursor: 41, sequence: 1))));
        var stored = Assert.Single(await TakeAsync(client, 1));
        var restartedSocket = SocketThatSends(self => self.EnqueueText(Change(cursor: 42, sequence: 1)));
        await using var restarted = CreateClient(() => restartedSocket);
        var request = byToken
            ? Subscription with { StartAfterSequenceToken = stored.SequenceToken }
            : Subscription with { StartAfterSequenceNumber = stored.SequenceNumber };

        await foreach (var _ in restarted.SubscribeAsync(request))
        {
            break;
        }

        Assert.Contains("\"cursor\":\"features:41\"", Assert.Single(restartedSocket.SentMessages, IsSubscribe), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangesOfTheSubscriptionTheServerAddedItself_AreNotDelivered()
    {
        await using var client = CreateClient(() => SocketThatSends(self =>
        {
            self.EnqueueText(Change(cursor: 41, sequence: 1).Replace("\"layerId\":0", "\"layerId\":1", StringComparison.Ordinal).Replace("sub-1", "default", StringComparison.Ordinal));
            self.EnqueueText(Change(cursor: 42, sequence: 1));
            self.EnqueueText(Change(cursor: 42, sequence: 2).Replace("sub-1", "default", StringComparison.Ordinal));
            self.EnqueueText("""{"type":"error","code":"slow-consumer","message":"The connection is behind."}""");
        }));

        var received = await TakeAsync(client, 2);

        Assert.Equal((0, 42), (received[0].Source.LayerId, received[0].SequenceNumber));
        Assert.Equal("slow-consumer", received[1].Error?.Details);
    }

    [Fact]
    public async Task HeartbeatToken_NamesAChangeThatWasDelivered()
    {
        await using var client = CreateClient(() => ConnectedSocket((message, self) =>
        {
            if (IsPing(message))
            {
                self.EnqueueText("""{"type":"heartbeat","timestamp":"2026-05-01T12:00:05Z"}""");
            }
            else if (IsSubscribe(message))
            {
                self.EnqueueText(Change(cursor: 41, sequence: 1));
                self.EnqueueText(Change(cursor: 42, sequence: 1).Replace("sub-1", "default", StringComparison.Ordinal));
            }
        }));
        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest());
        await using var events = client.SubscribeAsync(Subscription).GetAsyncEnumerator();
        Assert.True(await events.MoveNextAsync());

        var heartbeat = await client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = connection.ConnectionId });

        Assert.Equal(("features:41", 41L), (heartbeat.ResumeToken, heartbeat.LastSequenceNumber));
    }

    [Fact]
    public async Task HeartbeatToken_StaysBeforeAChangeThatNoReaderHasTaken()
    {
        await using var client = CreateClient(() => ConnectedSocket((message, self) =>
        {
            if (IsPing(message))
            {
                self.EnqueueText("""{"type":"heartbeat","timestamp":"2026-05-01T12:00:05Z"}""");
            }
            else if (IsSubscribe(message))
            {
                EnqueueChanges(self, 41, 2);
            }
        }));
        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest());
        var request = new FeatureStreamHeartbeatRequest { ConnectionId = connection.ConnectionId };
        await using var events = client.SubscribeAsync(Subscription).GetAsyncEnumerator();
        Assert.True(await events.MoveNextAsync());

        var afterTheFirst = await client.HeartbeatAsync(request);
        Assert.True(await events.MoveNextAsync());
        var afterTheSecond = await client.HeartbeatAsync(request);

        Assert.Equal(("features:41", 41L), (afterTheFirst.ResumeToken, afterTheFirst.LastSequenceNumber));
        Assert.Equal(("features:42", 42L), (afterTheSecond.ResumeToken, afterTheSecond.LastSequenceNumber));
    }

    [Fact]
    public async Task HeartbeatToken_PassesTheUnreadChangesOfAnEndedSubscription()
    {
        var socket = ConnectedSocket((message, self) =>
        {
            if (message.Contains("\"unsubscribe\"", StringComparison.Ordinal))
            {
                self.EnqueueText("""{"type":"status","status":"unsubscribed","subscriptionId":"sub-1","timestamp":"2026-05-01T12:00:00Z"}""");
            }
        });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = new ManualClock() }, CancellationToken.None);
        session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));
        EnqueueChanges(socket, 41, 2);
        await UntilAsync(() => session.Progress.UnreadCount == 2);
        Assert.Null(session.LastRead.ResumeToken);

        await session.UnsubscribeAsync(SubscriptionId, CancellationToken.None);

        Assert.Equal("features:42", session.LastRead.ResumeToken);
    }

    [Fact]
    public async Task EventWithoutAnObjectId_HasNone()
    {
        await using var client = CreateClient(() => SocketThatSends(self =>
        {
            self.EnqueueText(Change(cursor: 41, sequence: 1).Replace("\"objectId\":41,", "", StringComparison.Ordinal));
            self.EnqueueText(SnapshotRow(1).Replace(",\"objectId\":1", "", StringComparison.Ordinal));
        }));

        var received = await TakeAsync(client, 2);

        Assert.All(received, item => Assert.Null(item.ObjectId));
    }

    [Fact]
    public async Task ConnectionLostDuringTheSnapshot_AsksForTheSnapshotAgain()
    {
        var resumed = SocketThatSends(self =>
        {
            self.EnqueueText(SnapshotRow(1));
            self.EnqueueText(SnapshotRow(2));
            self.EnqueueText(SubscribedAt50);
        });
        var sockets = new Queue<FakeFeatureStreamWebSocket>(
        [
            SocketThatSends(self =>
            {
                self.EnqueueText("""{"type":"reset","reason":"retention","head":"features:50"}""");
                self.EnqueueText(SnapshotRow(1));
                self.EnqueueError(new WebSocketException("dropped"));
            }),
            resumed,
        ]);
        await using var client = CreateClient(sockets.Dequeue);

        var received = new List<FeatureStreamEvent>();
        await foreach (var item in client.SubscribeAsync(Subscription with { StartAfterSequenceNumber = 7 }))
        {
            received.Add(item);
            if (item.Kind == FeatureStreamEventKind.Subscribed)
            {
                break;
            }
        }

        Assert.Contains("\"cursor\":\"features:7\"", Assert.Single(resumed.SentMessages, IsSubscribe), StringComparison.Ordinal);
        Assert.Equal([1L, 1L, 2L], received.Where(item => item.Kind == FeatureStreamEventKind.Insert).Select(item => item.ObjectId));
        Assert.All(received[..^1], item => Assert.Null(item.ResumeToken));
        Assert.Equal("features:50", received[^1].ResumeToken);
    }

    [Fact]
    public async Task ConnectionLostDuringTheFirstSnapshot_StartsWithoutACursorAgain()
    {
        var second = SocketThatSends(self =>
        {
            self.EnqueueText(SnapshotRow(1));
            self.EnqueueText(SnapshotRow(2));
        });
        var sockets = new Queue<FakeFeatureStreamWebSocket>(
        [
            ConnectedSocket((message, self) =>
            {
                if (IsSubscribe(message))
                {
                    self.EnqueueText(SnapshotRow(1));
                    self.EnqueueError(new WebSocketException("dropped"));
                }
            }, cursor: 50),
            second,
        ]);
        await using var client = CreateClient(sockets.Dequeue);

        var received = await TakeAsync(client, 3);

        Assert.DoesNotContain("\"cursor\"", Assert.Single(second.SentMessages, IsSubscribe), StringComparison.Ordinal);
        Assert.Equal([1L, 1L, 2L], received.Select(item => item.ObjectId));
    }

    [Fact]
    public async Task HeartbeatToken_StaysBeforeASnapshotThatNoReaderHasTaken()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = new ManualClock() }, CancellationToken.None);
        session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));

        socket.EnqueueText(SnapshotRow(1));
        socket.EnqueueText(Change(cursor: 51, sequence: 2).Replace("sub-1", "ended", StringComparison.Ordinal));
        socket.EnqueueText(SnapshotRow(2));

        await UntilAsync(() => session.Progress.UnreadCount == 2);
        Assert.Null(session.LastRead.ResumeToken);
    }

    [Fact]
    public async Task HeartbeatToken_IsEmptyWhileASecondReaderHasUnreadSnapshotRows()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = new ManualClock() }, CancellationToken.None);
        var first = session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));
        var second = session.RegisterSubscription("second", Buffer(FeatureStreamBackpressureMode.Wait));

        socket.EnqueueText(Change(cursor: 100, sequence: 100));
        await UntilAsync(() => session.Progress.UnreadCount == 1);
        await ReadOneAsync(first);
        socket.EnqueueText(SnapshotRow(1).Replace("sub-1", "second", StringComparison.Ordinal));
        await UntilAsync(() => session.Progress.UnreadCount == 1);
        Assert.Null(session.LastRead.ResumeToken);

        await ReadOneAsync(second);
        Assert.Equal("features:100", session.LastRead.ResumeToken);
    }

    [Fact]
    public async Task HeartbeatToken_StaysBeforeEarlierChangesThatTheServerReplaysToASecondReader()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = new ManualClock() }, CancellationToken.None);
        var fast = session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));
        var slow = session.RegisterSubscription("slow", Buffer(FeatureStreamBackpressureMode.Wait));
        slow.Position = new FeatureStreamPosition("features:60", null);

        socket.EnqueueText(Change(cursor: 100, sequence: 100));
        foreach (var cursor in new[] { 61, 62 })
        {
            socket.EnqueueText(Change(cursor, sequence: cursor).Replace("sub-1", "slow", StringComparison.Ordinal));
        }

        await UntilAsync(() => session.Progress.UnreadCount == 3);
        await ReadOneAsync(fast);
        Assert.Equal("features:60", session.LastRead.ResumeToken);

        await ReadOneAsync(slow);
        Assert.Equal("features:61", session.LastRead.ResumeToken);
    }

    [Fact]
    public async Task HeartbeatToken_StaysBeforeAChangeThatOneOfTwoReadersHasTaken()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = new ManualClock() }, CancellationToken.None);
        var first = session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));
        session.RegisterSubscription("second", Buffer(FeatureStreamBackpressureMode.Wait));

        socket.EnqueueText(Change(cursor: 49, sequence: 1));
        socket.EnqueueText(Change(cursor: 50, sequence: 2));
        await UntilAsync(() => session.Progress.UnreadCount == 2);
        await ReadOneAsync(first);
        await ReadOneAsync(first);
        socket.EnqueueText(Change(cursor: 50, sequence: 1).Replace("sub-1", "second", StringComparison.Ordinal));
        await UntilAsync(() => session.Progress.UnreadCount == 1);

        Assert.Equal("features:49", session.LastRead.ResumeToken);
    }

    [Fact]
    public async Task HeartbeatToken_StaysBeforeAChangeThatArrivesAfterALaterOne()
    {
        var socket = ConnectedSocket((_, _) => { });
        await using var session = await FeatureStreamConnectionSession.OpenAsync(
            socket, new HonuaFeatureStreamClientOptions { HeartbeatTimeout = HeartbeatTimeout, Clock = new ManualClock() }, CancellationToken.None);
        var reader = session.RegisterSubscription(SubscriptionId, Buffer(FeatureStreamBackpressureMode.Wait));

        socket.EnqueueText(Change(cursor: 99, sequence: 1));
        socket.EnqueueText(Change(cursor: 101, sequence: 2));
        await UntilAsync(() => session.Progress.UnreadCount == 2);
        await ReadOneAsync(reader);
        await ReadOneAsync(reader);
        socket.EnqueueText(Change(cursor: 100, sequence: 3));
        await UntilAsync(() => session.Progress.UnreadCount == 1);

        Assert.Equal("features:99", session.LastRead.ResumeToken);
    }

    private static async Task ReadOneAsync(FeatureStreamSubscriptionBuffer buffer)
    {
        await foreach (var step in buffer.DrainAsync(CancellationToken.None))
        {
            Assert.NotNull(step.Event);
            return;
        }
    }

    [Fact]
    public async Task ServerThatAcceptsAndThenCloses_EndsTheReaderAfterTheLastReconnectAttempt()
    {
        var connections = 0;
        await using var client = CreateClient(
            () =>
            {
                connections++;
                return SocketThatSends(self =>
                {
                    self.EnqueueText(SubscribedAt50);
                    self.EnqueueClose(WebSocketCloseStatus.PolicyViolation, "quota");
                });
            },
            reconnectAttempts: 3);

        var failure = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() => TakeAsync(client, 10));

        Assert.Equal(WebSocketCloseStatus.PolicyViolation, failure.CloseStatus);
        Assert.Equal(4, connections);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReaderThatRunsWhileTheStreamIsOpenedAgain_ContinuesAfterItsLastChange(bool attachAgain)
    {
        var replacement = SocketThatSends(self => self.EnqueueText(Change(cursor: 42, sequence: 1)));
        var sockets = new Queue<FakeFeatureStreamWebSocket>([SocketThatSends(self => self.EnqueueText(Change(cursor: 41, sequence: 1))), replacement]);
        await using var client = CreateClient(sockets.Dequeue);
        var reader = new RunningReader(client, count: 2);
        await UntilAsync(() => reader.Received.Count == 1);

        await client.ReconnectAsync(new FeatureStreamReconnectRequest { ConnectionId = "previous", Subscriptions = attachAgain ? [Subscription] : [] });
        await reader.Completion;

        Assert.Equal([41, 42], reader.Received.Select(change => change.SequenceNumber));
        Assert.Contains("\"cursor\":\"features:41\"", replacement.SentMessages.Last(IsSubscribe), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReaderWhoseSubscriptionAnotherReaderContinues_Ends()
    {
        var clock = new ManualClock();
        var second = SocketThatSends(self => self.EnqueueText(Change(cursor: 42, sequence: 1)));
        var sockets = new Queue<FakeFeatureStreamWebSocket>([SocketThatSends(self => self.EnqueueText(Change(cursor: 41, sequence: 1))), second]);
        await using var client = CreateClient(sockets.Dequeue, clock: clock, reconnectDelay: TimeSpan.FromMilliseconds(200));
        var first = new RunningReader(client, count: 10);
        await UntilAsync(() => first.Received.Count == 1);

        await OpenAsync(client, reconnect: true);
        var next = new RunningReader(client, count: 2);
        await UntilAsync(() => next.Received.Count == 1);
        await clock.TimerSetAsync(TimeSpan.FromMilliseconds(200));
        clock.Advance(TimeSpan.FromMilliseconds(200));
        await first.Completion;
        EnqueueChanges(second, 43, 1);
        await next.Completion;

        Assert.Equal([41], first.Received.Select(change => change.SequenceNumber));
        Assert.Equal([42, 43], next.Received.Select(change => change.SequenceNumber));
    }

    private static FakeFeatureStreamWebSocket SocketThatSends(Action<FakeFeatureStreamWebSocket> onSubscribe)
        => ConnectedSocket((message, self) =>
        {
            if (IsSubscribe(message))
            {
                onSubscribe(self);
            }
        });

    private static string Change(int cursor, int sequence)
        => $$$"""{"type":"feature-change","eventId":"ev-{{{cursor}}}","cursor":{{{cursor}}},"resumeCursor":"features:{{{cursor}}}","sequence":{{{sequence}}},"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":0,"featureId":"{{{cursor}}}","objectId":{{{cursor}}},"operation":"insert","subscriptionId":"sub-1"}""";

    private static string SnapshotRow(int objectId)
        => $$$"""{"type":"snapshot-feature","subscriptionId":"sub-1","sequence":{{{objectId}}},"cursor":50,"serviceId":"parcels","layerId":0,"featureId":"{{{objectId}}}","objectId":{{{objectId}}}}""";

    private sealed class RunningReader
    {
        public RunningReader(HonuaFeatureStreamClient client, int count) => Completion = Task.Run(() => CollectAsync(client, Received, count));

        public List<FeatureStreamEvent> Received { get; } = [];

        public Task Completion { get; }
    }
}
