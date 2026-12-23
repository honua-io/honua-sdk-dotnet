// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamEdgeCaseTests
{
    private static readonly Guid TestSessionId = Guid.Parse("22222222-3333-4444-5555-666666666666");

    [Fact]
    public async Task SubscribeAsync_TranslatesResetSnapshotBatchAndIncompleteSnapshot()
    {
        var socket = new FakeFeatureStreamWebSocket((msg, ws) =>
        {
            if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
            {
                ws.EnqueueBinary([1, 2, 3]);
                ws.EnqueueText("""{"type":"reset","reason":"retention","head":"features:50"}""");
                ws.EnqueueText("""{"type":"snapshot","snapshotId":"s-1","subscriptionId":"sub-snap","sequence":1,"cursor":50,"resumeCursor":"features:50","reason":"initial","serviceId":"parcels","layerIds":[0],"featureCount":1,"complete":false,"features":[{"id":"7","sourceId":"parcels","layerId":0,"feature":{"type":"Feature","id":"7","geometry":{"type":"Point","coordinates":[0,0]},"properties":{"k":"v"}}}]}""");
                ws.EnqueueText("""{"type":"snapshot-end","snapshotId":"s-2","subscriptionId":"sub-snap","sequence":2,"cursor":50,"featureCount":1,"complete":false}""");
            }

            return Task.CompletedTask;
        });
        socket.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions { BaseAddress = new Uri("https://maps.honua.test/") },
            () => socket);

        var items = new List<FeatureStreamEvent>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
        {
            SubscriptionId = "sub-snap",
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        }, cts.Token))
        {
            items.Add(ev);
            if (items.Count == 4)
            {
                break;
            }
        }

        Assert.Equal(FeatureStreamEventKind.Error, items[0].Kind);
        Assert.Equal("features:50", items[0].ResumeToken);
        Assert.Equal(50, items[0].SequenceNumber);

        Assert.Equal(FeatureStreamEventKind.Insert, items[1].Kind);
        Assert.Equal(7, items[1].ObjectId);
        Assert.Equal("v", items[1].Attributes["k"].GetString());

        Assert.Equal(FeatureStreamEventKind.Error, items[2].Kind);
        Assert.Equal("snapshot-incomplete", items[2].Error?.Details);
        Assert.Equal(FeatureStreamEventKind.Error, items[3].Kind);
    }

    [Fact]
    public async Task SubscribeAsync_DoesNotReconnectWhenAutoReconnectDisabled()
    {
        var connectCount = 0;
        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/"),
                AutoReconnect = false,
            },
            () =>
            {
                Interlocked.Increment(ref connectCount);
                var ws = new FakeFeatureStreamWebSocket((msg, self) =>
                {
                    if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
                    {
                        self.EnqueueError(new WebSocketException("dropped"));
                    }

                    return Task.CompletedTask;
                });
                ws.EnqueueText(ConnectedFrame(TestSessionId));
                return ws;
            });

        var ex = await Assert.ThrowsAsync<HonuaFeatureStreamException>(async () =>
        {
            await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
            {
                SubscriptionId = "sub-drop",
                Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            }))
            {
                Assert.Fail($"Unexpected event {ev.Kind} after transport error.");
            }
        });

        Assert.Equal("connection-lost", ex.ErrorCode);
        Assert.Equal(1, connectCount);
    }

    [Fact]
    public async Task HeartbeatAsync_UnknownConnection_Throws()
    {
        await using var client = CreateClient(new ManualClock(), (_, _) => Task.CompletedTask);

        await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = "none" }));
    }

    [Fact]
    public async Task HeartbeatAsync_NoReplyWithinTheTimeout_Throws()
    {
        var clock = new ManualClock();
        await using var client = CreateClient(clock, (message, _) =>
        {
            if (FeatureStreamTestSupport.IsPing(message))
            {
                clock.Advance(FeatureStreamTestSupport.HeartbeatTimeout);
            }

            return Task.CompletedTask;
        });
        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest());

        var failure = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = connection.ConnectionId }));

        Assert.Equal("heartbeat-timeout", failure.ErrorCode);
    }

    [Fact]
    public async Task UnsubscribeAsync_ServerRefuses_ThrowsTheServersError()
    {
        await using var client = CreateClient(new ManualClock(), (message, socket) =>
        {
            if (message.Contains("\"type\":\"unsubscribe\"", StringComparison.Ordinal))
            {
                socket.EnqueueText("""{"type":"error","code":"subscription-not-found","message":"Subscription was not found.","subscriptionId":"missing-sub"}""");
            }

            return Task.CompletedTask;
        });
        await client.ConnectAsync(new FeatureStreamConnectRequest());

        var failure = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.UnsubscribeAsync(new FeatureStreamUnsubscribeRequest { SubscriptionId = "missing-sub" }));

        Assert.Equal("subscription-not-found", failure.ErrorCode);
        Assert.Equal(HonuaFailureKind.NotFound, failure.FailureReceipt?.Kind);
    }

    [Fact]
    public async Task SubscribeAsync_RejectsUnsupportedFilterLanguage()
    {
        var ws = new FakeFeatureStreamWebSocket();
        ws.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions { BaseAddress = new Uri("https://maps.honua.test/") },
            () => ws);

        var ex = await Assert.ThrowsAsync<HonuaFeatureStreamException>(async () =>
        {
            await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
            {
                SubscriptionId = "sub-bad-lang",
                Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
                Filter = "status = 'open'",
                FilterLanguage = FeatureFilterLanguage.FesXml,
            }))
            {
                Assert.Fail($"Unexpected event {ev.Kind} for unsupported filter language.");
            }
        });

        Assert.Equal("unsupported-filter-language", ex.ErrorCode);
    }

    [Fact]
    public async Task ConnectAsync_FailsWhenServerRejectsHandshake()
    {
        var ws = new FakeFeatureStreamWebSocket();
        ws.EnqueueText("""{"type":"error","code":"unauthorized","message":"Token expired"}""");

        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions { BaseAddress = new Uri("https://maps.honua.test/") },
            () => ws);

        var ex = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.ConnectAsync(new FeatureStreamConnectRequest()));

        Assert.Equal("unauthorized", ex.ErrorCode);
        Assert.Equal(HonuaFailureKind.Authentication, ex.FailureReceipt?.Kind);
    }

    [Fact]
    public async Task ConnectAsync_TimesOutWhenServerNeverSendsConnectedHandshake()
    {
        var ws = new FakeFeatureStreamWebSocket();
        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://user:secret@maps.honua.test/"),
                Timeout = TimeSpan.FromMilliseconds(80),
            },
            () => ws);

        var ex = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.ConnectAsync(new FeatureStreamConnectRequest()));

        Assert.Equal("connect-timeout", ex.ErrorCode);
        Assert.Contains("wss://maps.honua.test/", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubscribeAsync_MultiFeatureSnapshotBatchAcceptedByEventProcessor()
    {
        var socket = new FakeFeatureStreamWebSocket((msg, ws) =>
        {
            if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
            {
                ws.EnqueueText("""{"type":"snapshot","snapshotId":"snap-9","subscriptionId":"sub-batch","sequence":1,"cursor":60,"resumeCursor":"features:60","reason":"initial","serviceId":"parcels","layerIds":[0],"featureCount":3,"complete":true,"features":[{"id":"1","sourceId":"parcels","layerId":0,"feature":{"type":"Feature","id":"1","properties":{"n":"a"}}},{"id":"2","sourceId":"parcels","layerId":0,"feature":{"type":"Feature","id":"2","properties":{"n":"b"}}},{"id":"3","sourceId":"parcels","layerId":0,"feature":{"type":"Feature","id":"3","properties":{"n":"c"}}}]}""");
            }

            return Task.CompletedTask;
        });
        socket.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions { BaseAddress = new Uri("https://maps.honua.test/") },
            () => socket);

        var processor = new FeatureStreamEventProcessor();
        var acceptedIds = new List<string?>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
        {
            SubscriptionId = "sub-batch",
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        }, cts.Token))
        {
            Assert.True(processor.Process(ev).Accepted);
            acceptedIds.Add(ev.FeatureId);
            if (acceptedIds.Count == 3)
            {
                break;
            }
        }

        Assert.Equal(new string?[] { "1", "2", "3" }, acceptedIds);
    }

    [Fact]
    public async Task SubscribeAsync_ConcurrentSubscriptionsReuseSingleSessionWithoutDisposingPeer()
    {
        var connectCount = 0;
        var ws = new FakeFeatureStreamWebSocket((msg, self) =>
        {
            if (msg.Contains("\"subscriptionId\":\"sub-a\"", StringComparison.Ordinal))
            {
                self.EnqueueText("""{"type":"feature-change","eventId":"ea-1","cursor":1,"resumeCursor":"features:1","sequence":1,"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":0,"featureId":"1","objectId":1,"operation":"insert","subscriptionId":"sub-a"}""");
            }
            else if (msg.Contains("\"subscriptionId\":\"sub-b\"", StringComparison.Ordinal))
            {
                self.EnqueueText("""{"type":"feature-change","eventId":"eb-1","cursor":2,"resumeCursor":"features:2","sequence":1,"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":1,"featureId":"2","objectId":2,"operation":"insert","subscriptionId":"sub-b"}""");
            }

            return Task.CompletedTask;
        });
        ws.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = new HonuaFeatureStreamClient(
            new HonuaFeatureStreamClientOptions { BaseAddress = new Uri("https://maps.honua.test/") },
            async (_, _, ct) =>
            {
                Interlocked.Increment(ref connectCount);
                await Task.Delay(30, ct);
                return ws;
            });

        var results = await Task.WhenAll(
            ReadSingleEventAsync(client, "sub-a", 0),
            ReadSingleEventAsync(client, "sub-b", 1));

        Assert.Equal(1, connectCount);
        Assert.Equal("ea-1", results[0].SequenceToken);
        Assert.Equal("eb-1", results[1].SequenceToken);
    }

    [Fact]
    public async Task SubscribeAsync_ReconnectRetriesTransientConnectOpenFailures()
    {
        var attempt = 0;
        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/"),
                AutoReconnect = true,
                MaxReconnectAttempts = 3,
                ReconnectBaseDelay = TimeSpan.Zero,
                ReconnectMaxDelay = TimeSpan.Zero,
            },
            () => CreateFlakyReconnectSocket(Interlocked.Increment(ref attempt)));

        var ids = new List<string?>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
        {
            SubscriptionId = "sub-retry",
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        }, cts.Token))
        {
            ids.Add(ev.SequenceToken);
            if (ids.Count == 2)
            {
                break;
            }
        }

        Assert.Equal(3, attempt);
        Assert.Equal(new string?[] { "e-1", "e-2" }, ids);
    }

    private static FakeFeatureStreamWebSocket CreateFlakyReconnectSocket(int current)
    {
        if (current == 2)
        {
            throw new WebSocketException("Server still restarting");
        }

        var ws = new FakeFeatureStreamWebSocket((msg, self) =>
        {
            if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
            {
                if (current == 1)
                {
                    self.EnqueueText("""{"type":"feature-change","eventId":"e-1","cursor":10,"resumeCursor":"features:10","sequence":1,"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":0,"featureId":"1","objectId":1,"operation":"insert","subscriptionId":"sub-retry"}""");
                    self.EnqueueClose((WebSocketCloseStatus)1012, "Restarting");
                }
                else
                {
                    self.EnqueueText("""{"type":"feature-change","eventId":"e-2","cursor":11,"resumeCursor":"features:11","sequence":2,"timestamp":"2026-05-01T12:00:01Z","serviceId":"parcels","layerId":0,"featureId":"2","objectId":2,"operation":"update","subscriptionId":"sub-retry"}""");
                }
            }

            return Task.CompletedTask;
        });
        ws.EnqueueText(ConnectedFrame(TestSessionId));
        return ws;
    }

    private static async Task<FeatureStreamEvent> ReadSingleEventAsync(
        HonuaFeatureStreamClient client,
        string subscriptionId,
        int layerId)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
        {
            SubscriptionId = subscriptionId,
            Source = new FeatureSource { ServiceId = "parcels", LayerId = layerId },
        }, cts.Token))
        {
            return ev;
        }

        throw new InvalidOperationException("Subscription ended before yielding an event.");
    }

    private static HonuaFeatureStreamClient CreateClient(
        ManualClock clock,
        Func<string, FakeFeatureStreamWebSocket, Task> onClientMessage)
    {
        var socket = new FakeFeatureStreamWebSocket(onClientMessage);
        socket.EnqueueText(ConnectedFrame(TestSessionId));
        return CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/"),
                HeartbeatTimeout = FeatureStreamTestSupport.HeartbeatTimeout,
                Clock = clock,
            },
            () => socket);
    }

    private static HonuaFeatureStreamClient CreateClient(
        HonuaFeatureStreamClientOptions options,
        Func<WebSocket> factory)
        => new(options, async (_, _, _) =>
        {
            await Task.Yield();
            return factory();
        });

    private static string ConnectedFrame(Guid sessionId)
        => $$"""{"type":"status","status":"connected","message":"Feature stream connected.","sessionId":"{{sessionId}}","timestamp":"2026-05-01T12:00:00Z"}""";
}
