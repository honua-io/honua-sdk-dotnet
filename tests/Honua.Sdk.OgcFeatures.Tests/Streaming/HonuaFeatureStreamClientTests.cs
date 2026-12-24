// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using Honua.Sdk.OgcFeatures.Streaming.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class HonuaFeatureStreamClientTests
{
    private static readonly Guid TestSessionId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public async Task ConnectAsync_UpgradesToWssWithAuthHeadersAndReadsConnectedFrame()
    {
        Uri? capturedUri = null;
        IReadOnlyDictionary<string, string>? capturedHeaders = null;
        var socket = new FakeFeatureStreamWebSocket();
        socket.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/prefix/"),
                ApiKey = "secret-key",
                BearerToken = "jwt-token",
            },
            (uri, headers) =>
            {
                capturedUri = uri;
                capturedHeaders = headers;
                return socket;
            });

        var connection = await client.ConnectAsync(new FeatureStreamConnectRequest
        {
            ClientId = "field-tablet-1",
            Subscriptions =
            [
                new FeatureStreamSubscribeRequest
                {
                    SubscriptionId = "sub-1",
                    Source = new FeatureSource { ServiceId = "parcels", LayerId = 2 },
                    Filter = "status = 'open'",
                },
            ],
        });

        Assert.Equal("honua-feature-stream", client.ProviderName);
        Assert.True(client.StreamCapabilities.SupportsConnect);
        Assert.True(client.StreamCapabilities.SupportsReconnect);
        Assert.True(client.StreamCapabilities.SupportsResumeTokens);
        Assert.Equal(TestSessionId.ToString(), connection.ConnectionId);
        Assert.Equal(FeatureStreamConnectionState.Connected, connection.State);
        Assert.Equal("wss://maps.honua.test/prefix/api/v1/streaming/features?clientLabel=field-tablet-1", capturedUri?.ToString());
        Assert.Equal("secret-key", capturedHeaders?["X-API-Key"]);
        Assert.Equal("Bearer jwt-token", capturedHeaders?["Authorization"]);

        var sent = Assert.Single(socket.SentMessages);
        using var doc = JsonDocument.Parse(sent);
        Assert.Equal("subscribe", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal("sub-1", doc.RootElement.GetProperty("subscriptionId").GetString());
        Assert.Equal("parcels", doc.RootElement.GetProperty("serviceId").GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("layerId").GetInt32());
        Assert.Equal("cql2-text", doc.RootElement.GetProperty("filterLang").GetString());
    }

    [Fact]
    public async Task ConnectAsync_RejectsNonLoopbackHttpWhenCredentialsConfigured()
    {
        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("http://remote.honua.test/"),
                ApiKey = "secret-key",
            },
            (_, _) => throw new InvalidOperationException("Factory should not be called."));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ConnectAsync(new FeatureStreamConnectRequest()));
    }

    [Fact]
    public async Task SubscribeAsync_YieldsChangeEventsSnapshotsHeartbeatsAndErrors()
    {
        var socket = CreateRichEventSocket();
        await using var client = CreateClient(DefaultOptions(), (_, _) => socket);

        var received = await CollectEventsAsync(client, new FeatureStreamSubscribeRequest
        {
            SubscriptionId = "sub-1",
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            Bbox = new FeatureBoundingBox { MinX = -158, MinY = 21, MaxX = -157, MaxY = 22, Crs = "EPSG:4326" },
            TimeFilter = new FeatureTimeFilter { Start = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero) },
        }, count: 6);

        Assert.Equal(FeatureStreamEventKind.Subscribed, received[0].Kind);
        Assert.Equal("features:10", received[0].ResumeToken);
        Assert.Equal(FeatureStreamEventKind.Insert, received[1].Kind);
        Assert.Equal("Alpha", received[1].Attributes["name"].GetString());
        Assert.Equal(FeatureStreamEventKind.Update, received[2].Kind);
        Assert.Equal("features:11", received[2].ResumeToken);
        Assert.Equal("Point", received[2].Geometry?.GetProperty("type").GetString());
        Assert.Equal(FeatureStreamEventKind.Delete, received[3].Kind);
        Assert.Equal("features:12", received[3].ResumeToken);
        Assert.Equal(FeatureStreamEventKind.Heartbeat, received[4].Kind);
        Assert.Equal(FeatureStreamEventKind.Error, received[5].Kind);
        Assert.Equal("invalid-filter", received[5].Error?.Details);
    }

    [Fact]
    public async Task SubscribeAsync_ReconnectsAndResumesFromLastCursorAfterTransportDrop()
    {
        var connectUris = new List<Uri>();
        var subscribePayloads = new List<string>();
        var attempt = 0;

        await using var client = CreateClient(
            FastReconnectOptions(),
            (uri, _) => CreateReconnectSocket(uri, connectUris, subscribePayloads, Interlocked.Increment(ref attempt)));

        var events = await CollectEventsAsync(client, new FeatureStreamSubscribeRequest
        {
            SubscriptionId = "sub-resume",
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        }, count: 2);

        Assert.Equal(2, connectUris.Count);
        Assert.All(connectUris, uri => Assert.DoesNotContain("cursor=", uri.Query, StringComparison.Ordinal));

        Assert.Equal(2, subscribePayloads.Count);
        using var secondSub = JsonDocument.Parse(subscribePayloads[1]);
        Assert.Equal("features:41", secondSub.RootElement.GetProperty("cursor").GetString());
        Assert.Equal("ev-41", events[0].EventId);
        Assert.Equal("ev-42", events[1].EventId);
    }

    [Fact]
    public async Task SubscribeAsync_RejectsOversizedFrameWithoutReconnecting()
    {
        var connectCount = 0;
        await using var client = CreateClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://maps.honua.test/"),
                MaxMessageBytes = 128,
                AutoReconnect = true,
                MaxReconnectAttempts = 3,
                ReconnectBaseDelay = TimeSpan.Zero,
            },
            (_, _) =>
            {
                Interlocked.Increment(ref connectCount);
                var ws = new FakeFeatureStreamWebSocket((msg, self) =>
                {
                    if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
                    {
                        self.EnqueueFragmentedText(new string('a', 80), new string('b', 80));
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
                SubscriptionId = "sub-oversize",
                Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            }))
            {
                Assert.Fail($"Unexpected event {ev.Kind} after oversized frame.");
            }
        });

        Assert.Equal("message-too-large", ex.ErrorCode);
        Assert.Equal(HonuaFailureKind.Validation, ex.FailureReceipt?.Kind);
        Assert.Equal(1, connectCount);
    }

    [Fact]
    public async Task SubscribeAsync_PropagatesCancellationImmediately()
    {
        var ws = new FakeFeatureStreamWebSocket();
        ws.EnqueueText(ConnectedFrame(TestSessionId));

        await using var client = CreateClient(DefaultOptions(), (_, _) => ws);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var ev in client.SubscribeAsync(new FeatureStreamSubscribeRequest
            {
                SubscriptionId = "sub-cancel",
                Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
            }, cts.Token))
            {
                Assert.Fail($"Unexpected event {ev.Kind} before cancellation.");
            }
        });
    }

    [Fact]
    public async Task HeartbeatAndUnsubscribeAndReconnect_FollowServerControlProtocol()
    {
        Uri? reconnectUri = null;
        var socket1 = new FakeFeatureStreamWebSocket((msg, ws) =>
        {
            if (msg.Contains("\"type\":\"ping\"", StringComparison.Ordinal))
            {
                ws.EnqueueText($$"""{"type":"status","status":"ok","message":"Feature stream is connected.","sessionId":"{{TestSessionId}}","timestamp":"2026-05-01T12:01:00Z"}""");
            }
            else if (msg.Contains("\"type\":\"unsubscribe\"", StringComparison.Ordinal))
            {
                ws.EnqueueText("""{"type":"status","status":"unsubscribed","message":"Subscription removed.","subscriptionId":"sub-a"}""");
            }

            return Task.CompletedTask;
        });
        socket1.EnqueueText(ConnectedFrame(TestSessionId));

        var socket2 = new FakeFeatureStreamWebSocket();
        socket2.EnqueueText(ConnectedFrame(Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee")));

        var call = 0;
        await using var client = CreateClient(DefaultOptions(), (uri, _) =>
        {
            if (Interlocked.Increment(ref call) == 1)
            {
                return socket1;
            }

            reconnectUri = uri;
            return socket2;
        });

        var conn = await client.ConnectAsync(new FeatureStreamConnectRequest());
        var heartbeat = await client.HeartbeatAsync(new FeatureStreamHeartbeatRequest { ConnectionId = conn.ConnectionId });
        Assert.Equal(TestSessionId.ToString(), heartbeat.ConnectionId);

        await client.UnsubscribeAsync(new FeatureStreamUnsubscribeRequest { SubscriptionId = "sub-a" });
        Assert.Contains(socket1.SentMessages, m => m.Contains("\"type\":\"unsubscribe\"", StringComparison.Ordinal));

        var reconnected = await client.ReconnectAsync(new FeatureStreamReconnectRequest
        {
            ConnectionId = conn.ConnectionId,
            LastSequenceNumber = 99,
        });

        Assert.Equal("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", reconnected.ConnectionId);
        Assert.Equal("features:99", reconnected.ResumeToken);
        Assert.DoesNotContain("cursor=", reconnectUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void AddHonuaFeatureStream_RegistersClientAndValidatesOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureStream(o =>
        {
            o.BaseAddress = new Uri("https://maps.honua.test/");
            o.ApiKey = "k";
            o.MaxMessageBytes = 1024 * 1024;
        });

        using var provider = services.BuildServiceProvider();
        var resolved = provider.GetRequiredService<IHonuaFeatureStreamClient>();
        Assert.IsType<HonuaFeatureStreamClient>(resolved);

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() =>
            invalid.AddHonuaFeatureStream(o => o.BaseAddress = null));
        Assert.Throws<HonuaConfigurationException>(() =>
            invalid.AddHonuaFeatureStream(o =>
            {
                o.BaseAddress = new Uri("https://maps.honua.test/");
                o.MaxMessageBytes = 0;
            }));
    }

    private static HonuaFeatureStreamClientOptions DefaultOptions()
        => new() { BaseAddress = new Uri("https://maps.honua.test/") };

    private static HonuaFeatureStreamClientOptions FastReconnectOptions()
        => new()
        {
            BaseAddress = new Uri("https://maps.honua.test/"),
            AutoReconnect = true,
            MaxReconnectAttempts = 3,
            ReconnectBaseDelay = TimeSpan.Zero,
            ReconnectMaxDelay = TimeSpan.Zero,
        };

    private static FakeFeatureStreamWebSocket CreateRichEventSocket()
    {
        var socket = new FakeFeatureStreamWebSocket((msg, ws) =>
        {
            if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
            {
                ws.EnqueueText("""{"type":"status","status":"subscribed","message":"Subscription accepted.","subscriptionId":"sub-1","cursor":10}""");
                ws.EnqueueText("""{"type":"snapshot-feature","snapshotId":"snap-1","subscriptionId":"sub-1","sequence":1,"cursor":10,"serviceId":"parcels","layerId":0,"featureId":"5","objectId":5,"attributes":{"name":"Alpha"}}""");
                ws.EnqueueFragmentedText(
                    """{"type":"feature-change","eventId":"ev-11","cursor":11,"resumeCursor":"features:11","sequence":2,"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels",""",
                    "\"layerId\":0,\"featureId\":\"9\",\"objectId\":9,\"operation\":\"update\",\"subscriptionId\":\"sub-1\",\"attributes\":{\"status\":\"active\"},\"geometry\":{\"type\":\"Point\",\"coordinates\":[-157.8,21.3]}}");
                ws.EnqueueText("""{"type":"feature-change","eventId":"ev-12","cursor":12,"resumeCursor":"features:12","sequence":3,"timestamp":"2026-05-01T12:00:05Z","serviceId":"parcels","layerId":0,"featureId":"9","objectId":9,"operation":"delete","subscriptionId":"sub-1"}""");
                ws.EnqueueText("""{"type":"heartbeat","timestamp":"2026-05-01T12:00:10Z"}""");
                ws.EnqueueText("""{"type":"error","code":"invalid-filter","message":"Bad filter","subscriptionId":"sub-1"}""");
            }

            return Task.CompletedTask;
        });
        socket.EnqueueText(ConnectedFrame(TestSessionId));
        return socket;
    }

    private static FakeFeatureStreamWebSocket CreateReconnectSocket(
        Uri uri,
        List<Uri> connectUris,
        List<string> subscribePayloads,
        int currentAttempt)
    {
        connectUris.Add(uri);
        var ws = new FakeFeatureStreamWebSocket((msg, self) =>
        {
            if (msg.Contains("\"type\":\"subscribe\"", StringComparison.Ordinal))
            {
                subscribePayloads.Add(msg);
                if (currentAttempt == 1)
                {
                    self.EnqueueText("""{"type":"feature-change","eventId":"ev-41","cursor":41,"resumeCursor":"features:41","sequence":1,"timestamp":"2026-05-01T12:00:00Z","serviceId":"parcels","layerId":0,"featureId":"1","objectId":1,"operation":"insert","subscriptionId":"sub-resume"}""");
                    self.EnqueueClose((WebSocketCloseStatus)1012, "Service restart");
                }
                else
                {
                    self.EnqueueText("""{"type":"feature-change","eventId":"ev-42","cursor":42,"resumeCursor":"features:42","sequence":2,"timestamp":"2026-05-01T12:00:01Z","serviceId":"parcels","layerId":0,"featureId":"2","objectId":2,"operation":"update","subscriptionId":"sub-resume"}""");
                }
            }

            return Task.CompletedTask;
        });
        ws.EnqueueText(ConnectedFrame(TestSessionId));
        return ws;
    }

    private static async Task<List<FeatureStreamEvent>> CollectEventsAsync(
        HonuaFeatureStreamClient client,
        FeatureStreamSubscribeRequest request,
        int count)
    {
        var items = new List<FeatureStreamEvent>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await foreach (var ev in client.SubscribeAsync(request, cts.Token))
        {
            items.Add(ev);
            if (items.Count == count)
            {
                break;
            }
        }

        return items;
    }

    private static HonuaFeatureStreamClient CreateClient(
        HonuaFeatureStreamClientOptions options,
        Func<Uri, IReadOnlyDictionary<string, string>, WebSocket> factory)
        => new(options, async (uri, headers, _) =>
        {
            await Task.Yield();
            return factory(uri, headers);
        });

    private static string ConnectedFrame(Guid sessionId)
        => $$"""{"type":"status","status":"connected","message":"Feature stream connected.","sessionId":"{{sessionId}}","timestamp":"2026-05-01T12:00:00Z"}""";

    [Fact]
    public async Task AddHonuaFeatureStream_SupportsConfigurePostConfigureAndValidateOnStart()
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureStream(new Uri("https://maps.honua.test/"), o => o.ApiKey = "initial");
        services.Configure<HonuaFeatureStreamClientOptions>(o => o.HeartbeatTimeout = TimeSpan.FromSeconds(15));
        services.PostConfigure<HonuaFeatureStreamClientOptions>(o => o.ApiKey = "post-configured");

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<HonuaFeatureStreamClientOptions>>().Value;
        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);

        Assert.Equal("post-configured", options.ApiKey);
        Assert.Equal(TimeSpan.FromSeconds(15), options.HeartbeatTimeout);
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureStreamClient>());

        var invalidServices = new ServiceCollection();
        invalidServices.AddHonuaFeatureStream(new Uri("https://maps.honua.test/"));
        invalidServices.PostConfigure<HonuaFeatureStreamClientOptions>(o => o.MaxMessageBytes = 0);
        using var invalidProvider = invalidServices.BuildServiceProvider();
        await Assert.ThrowsAsync<OptionsValidationException>(
            () => invalidProvider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None));
    }

    [Fact]
    public void AddHonuaFeatureStream_ReadsTheStreamSettingsOfAConfigurationSection()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Stream:BaseAddress"] = "https://maps.honua.test/",
            ["Stream:AutoReconnect"] = "false",
            ["Stream:MaxReconnectAttempts"] = "9",
            ["Stream:ReconnectBaseDelay"] = "00:00:01",
            ["Stream:ReconnectMaxDelay"] = "00:00:30",
            ["Stream:HeartbeatTimeout"] = "00:01:00",
            ["Stream:MaxMessageBytes"] = "2048",
            ["Stream:ReceiveBufferBytes"] = "1024",
        }).Build();
        var services = new ServiceCollection();
        services.AddHonuaFeatureStream(configuration.GetSection("Stream"));

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<HonuaFeatureStreamClientOptions>>().Value;

        Assert.False(options.AutoReconnect);
        Assert.Equal(9, options.MaxReconnectAttempts);
        Assert.Equal(TimeSpan.FromSeconds(1), options.ReconnectBaseDelay);
        Assert.Equal(TimeSpan.FromSeconds(30), options.ReconnectMaxDelay);
        Assert.Equal(TimeSpan.FromMinutes(1), options.HeartbeatTimeout);
        Assert.Equal(2048, options.MaxMessageBytes);
        Assert.Equal(1024, options.ReceiveBufferBytes);
    }

    [Fact]
    public async Task AddHonuaFeatureStream_RegistersSingletonAndDisposesWithContainer()
    {
        var services = new ServiceCollection();
        services.AddHonuaFeatureStream(new Uri("https://maps.honua.test/"));

        Assert.Contains(services, d => d.ServiceType == typeof(HonuaFeatureStreamClient) && d.Lifetime == ServiceLifetime.Singleton);
        Assert.Contains(services, d => d.ServiceType == typeof(IHonuaFeatureStreamClient) && d.Lifetime == ServiceLifetime.Singleton);

        IHonuaFeatureStreamClient first;
        await using (var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }))
        {
            first = provider.GetRequiredService<IHonuaFeatureStreamClient>();
            var second = provider.GetRequiredService<IHonuaFeatureStreamClient>();
            using var scope = provider.CreateScope();
            var scoped = scope.ServiceProvider.GetRequiredService<IHonuaFeatureStreamClient>();

            Assert.Same(first, second);
            Assert.Same(first, scoped);
        }

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            first.ConnectAsync(new FeatureStreamConnectRequest()));
    }
}
