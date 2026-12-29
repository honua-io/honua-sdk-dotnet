// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Xunit;
using static Honua.Sdk.OgcFeatures.Tests.Streaming.FeatureStreamTestSupport;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamReconnectTests
{
    private static readonly TimeSpan[] ExpectedBackoffDelays =
    [
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(500),
        TimeSpan.FromMilliseconds(1000),
        TimeSpan.FromMilliseconds(2000),
        TimeSpan.FromMilliseconds(4000),
        TimeSpan.FromMilliseconds(8000),
    ];

    [Fact]
    public async Task DefaultMaxReconnectAttempts_SurvivesFiveRefusalsAndResumesOnSixthAttempt()
    {
        var clock = new ManualClock();
        var options = new HonuaFeatureStreamClientOptions
        {
            BaseAddress = new Uri("https://maps.honua.test/"),
            HeartbeatTimeout = TimeSpan.FromMinutes(1),
            Clock = clock,
        };
        Assert.Equal(6, options.MaxReconnectAttempts);

        var attempts = 0;
        var subscribePayloads = new List<string>();
        await using var client = new HonuaFeatureStreamClient(
            options,
            (_, _, _) => ConnectAsync(Interlocked.Increment(ref attempts), subscribePayloads));

        var received = new List<FeatureStreamEvent>();
        await DriveReconnectsAndWaitAsync(client, received, clock);

        Assert.Equal(7, attempts);
        Assert.Equal(new[] { "e-1", "e-2" }, received.Select(ev => ev.EventId!).ToArray());
        Assert.Equal(2, subscribePayloads.Count);
        using var resumed = JsonDocument.Parse(subscribePayloads[1]);
        Assert.Equal("features:1", resumed.RootElement.GetProperty("cursor").GetString());
    }

    private static async Task DriveReconnectsAndWaitAsync(
        HonuaFeatureStreamClient client,
        List<FeatureStreamEvent> received,
        ManualClock clock)
    {
        var readTask = CollectAsync(client, received, 2);
        try
        {
            foreach (var delay in ExpectedBackoffDelays)
            {
                await clock.TimerSetAsync(delay);
                clock.Advance(delay);
            }
        }
        finally
        {
            await readTask;
        }
    }

    private static Task<WebSocket> ConnectAsync(int attempt, List<string> subscribePayloads)
    {
        if (attempt is >= 2 and <= 6)
        {
            return Task.FromException<WebSocket>(new WebSocketException($"refused #{attempt - 1}"));
        }

        var socket = ConnectedSocket((message, self) =>
        {
            if (!IsSubscribe(message))
            {
                return;
            }

            subscribePayloads.Add(message);
            if (attempt == 1)
            {
                EnqueueChanges(self, 1, 1);
                self.EnqueueError(new WebSocketException("stream cut"));
            }
            else
            {
                EnqueueChanges(self, 2, 1);
            }
        });

        return Task.FromResult<WebSocket>(socket);
    }
}
