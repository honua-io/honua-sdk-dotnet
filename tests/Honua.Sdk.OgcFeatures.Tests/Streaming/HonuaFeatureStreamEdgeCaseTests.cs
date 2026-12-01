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
            await foreach (var _ in client.SubscribeAsync(new FeatureStreamSubscribeRequest
            {
                SubscriptionId = "sub-drop",
                Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            }))
            {
            }
        });

        Assert.Equal("connection-lost", ex.ErrorCode);
        Assert.Equal(1, connectCount);
    }

    [Fact]
    public async Task HeartbeatAndUnsubscribe_HandleTimeoutsAndErrors()
    {
        var ws = new FakeFeatureStreamWebSocket((msg, self) =>
        {
            if (msg.Contains("\"type\":\"unsubscribe\"", StringComparison.Ordinal))
            {
                self.EnqueueText("""{"type":"error","code":"subscription-not-found","message":"Subscription was not found.","subscriptionId":"missing-sub"}""");
            }

            return Task.CompletedTask;
        });
        ws.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("http://localhost:5000/"),
                ApiKey = "dev-key",
                HeartbeatTimeout = TimeSpan.FromMilliseconds(80),
            },
            () => ws);

        await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = "none" }));

        var conn = await client.ConnectAsync(new FeatureStreamConnectRequest());
        var timeoutEx = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = conn.ConnectionId }));
        Assert.Equal("heartbeat-timeout", timeoutEx.ErrorCode);

        var unsubEx = await Assert.ThrowsAsync<HonuaFeatureStreamException>(() =>
            client.UnsubscribeAsync(new FeatureStreamUnsubscribeRequest { SubscriptionId = "missing-sub" }));
        Assert.Equal("subscription-not-found", unsubEx.ErrorCode);
        Assert.Equal(HonuaFailureKind.NotFound, unsubEx.FailureReceipt?.Kind);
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
            await foreach (var _ in client.SubscribeAsync(new FeatureStreamSubscribeRequest
            {
                SubscriptionId = "sub-bad-lang",
                Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
                Filter = "status = 'open'",
                FilterLanguage = FeatureFilterLanguage.FesXml,
            }))
            {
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
