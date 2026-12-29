// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.WebSockets;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

internal static class FeatureStreamTestSupport
{
    internal const string SubscriptionId = "sub-1";
    internal static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromMilliseconds(300);
    internal static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(60);

    internal const string Heartbeat = """{"type":"heartbeat","timestamp":"2026-05-01T12:00:00Z"}""";

    internal static readonly FeatureStreamSubscribeRequest Subscription = new()
    {
        SubscriptionId = SubscriptionId,
        Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
    };

    internal static FeatureStreamBackpressureOptions Buffer(FeatureStreamBackpressureMode mode) => new() { Capacity = 2, Mode = mode };

    internal static bool IsSubscribe(string message) => message.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal);

    internal static bool IsPing(string message) => message.Contains("\"type\":\"ping\"", StringComparison.Ordinal);

    internal static Task OpenAsync(HonuaFeatureStreamClient client, bool reconnect)
        => reconnect
            ? client.ReconnectAsync(new FeatureStreamReconnectRequest { ConnectionId = "previous", Subscriptions = [Subscription] })
            : client.ConnectAsync(new FeatureStreamConnectRequest { Subscriptions = [Subscription] });

    internal static Task OpenAsync(HonuaFeatureStreamClient client, FeatureStreamBackpressureOptions backpressure)
        => client.ConnectAsync(new FeatureStreamConnectRequest { Subscriptions = [Subscription], Backpressure = backpressure });

    internal static async Task<List<FeatureStreamEvent>> TakeAsync(HonuaFeatureStreamClient client, int count)
    {
        var received = new List<FeatureStreamEvent>();
        await CollectAsync(client, received, count);
        return received;
    }

    internal static async Task CollectAsync(HonuaFeatureStreamClient client, List<FeatureStreamEvent> received, int count)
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

    internal static Task DrainedAsync(FakeFeatureStreamWebSocket socket) => UntilAsync(() => socket.EveryFrameWasHandled);

    internal static async Task UntilAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(TestLimit);
        while (!condition())
        {
            await Task.Delay(5, limit.Token);
        }
    }

    internal static void EnqueueChanges(FakeFeatureStreamWebSocket socket, int first, int count)
    {
        foreach (var sequence in Enumerable.Range(first, count))
        {
            socket.EnqueueText($$"""{"type":"feature-change","eventId":"e-{{sequence}}","cursor":{{sequence}},"resumeCursor":"features:{{sequence}}","sequence":{{sequence}},"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":0,"featureId":"{{sequence}}","objectId":{{sequence}},"operation":"insert","subscriptionId":"{{SubscriptionId}}"}""");
        }
    }

    internal static FakeFeatureStreamWebSocket ConnectedSocket(Action<string, FakeFeatureStreamWebSocket> onMessage, int? cursor = null)
    {
        var socket = new FakeFeatureStreamWebSocket((message, self) =>
        {
            onMessage(message, self);
            return Task.CompletedTask;
        });
        socket.EnqueueText(ConnectedFrame(cursor));
        return socket;
    }

    internal static string ConnectedFrame(int? cursor)
        => $$"""{"type":"status","status":"connected","sessionId":"{{Guid.NewGuid()}}","timestamp":"2026-05-01T12:00:00Z","cursor":{{cursor?.ToString(CultureInfo.InvariantCulture) ?? "null"}}}""";

    internal static HonuaFeatureStreamClient CreateClient(Func<FakeFeatureStreamWebSocket> nextSocket, int reconnectAttempts = 1, ManualClock? clock = null, TimeSpan reconnectDelay = default)
        => new(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/"),
                HeartbeatTimeout = HeartbeatTimeout,
                ReconnectBaseDelay = reconnectDelay,
                MaxReconnectAttempts = reconnectAttempts,
                Clock = clock ?? new ManualClock(),
            },
            (_, _, _) => Task.FromResult<WebSocket>(nextSocket()));
}
