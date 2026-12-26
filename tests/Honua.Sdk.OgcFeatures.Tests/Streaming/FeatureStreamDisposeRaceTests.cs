// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using System.Text;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

public sealed class FeatureStreamDisposeRaceTests
{
    [Fact]
    public async Task ConnectAsync_DisposedWhileHandshakeInFlight_DisposesSocketAndThrowsObjectDisposed()
    {
        var connectEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseConnect = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var socket = new TrackingWebSocket();

        var client = new HonuaFeatureStreamClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://honua.example.test"),
                Timeout = TimeSpan.FromSeconds(5),
            },
            async (_, _, _) =>
            {
                connectEntered.SetResult();
                await releaseConnect.Task.ConfigureAwait(false);
                socket.EnqueueHandshake();
                return socket;
            });

        var connectTask = client.ConnectAsync(new FeatureStreamConnectRequest
        {
            Subscriptions = [FeatureStreamTestSupport.Subscription],
        });

        await connectEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disposeTask = client.DisposeAsync().AsTask();
        await Task.Delay(25);
        releaseConnect.SetResult();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => connectTask.WaitAsync(TimeSpan.FromSeconds(5)));
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(socket.WasDisposed, "Socket created during concurrent DisposeAsync was leaked.");
    }

    [Fact]
    public async Task SessionDispose_WhileReceivePending_DoesNotDisposeSocketBeforeReceiveExits()
    {
        var receiveEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseReceive = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var socket = new BlockingReceiveWebSocket(receiveEntered, releaseReceive);
        socket.EnqueueHandshake();

        var session = await FeatureStreamConnectionSession.OpenAsync(
            socket,
            new HonuaFeatureStreamClientOptions { BaseAddress = new Uri("https://honua.example.test") },
            CancellationToken.None);

        await receiveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        session.Dispose();
        var disposedWhileReceiving = socket.WasDisposed;
        releaseReceive.SetResult();

        Assert.False(disposedWhileReceiving, "Synchronous Dispose() disposed WebSocket before receive loop exited.");
        await session.DisposeAsync();
    }

    [Fact]
    public async Task ConnectAsync_AttachThrowsDuringConcurrentDispose_DisposesSocket()
    {
        HonuaFeatureStreamClient? client = null;
        Task? disposeTask = null;
        var socket = new TrackingWebSocket(() =>
        {
            disposeTask = client!.DisposeAsync().AsTask();
            throw new IOException("Simulated subscribe frame send failure.");
        });

        client = new HonuaFeatureStreamClient(
            new HonuaFeatureStreamClientOptions
            {
                BaseAddress = new Uri("https://honua.example.test"),
                Timeout = TimeSpan.FromSeconds(5),
            },
            (_, _, _) =>
            {
                socket.EnqueueHandshake();
                return Task.FromResult<WebSocket>(socket);
            });

        await Assert.ThrowsAsync<IOException>(() =>
            client.ConnectAsync(new FeatureStreamConnectRequest { Subscriptions = [FeatureStreamTestSupport.Subscription] })
                .WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.NotNull(disposeTask);
        await disposeTask!.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(socket.WasDisposed, "Socket created before AttachSubscriptionsAsync failed during DisposeAsync was leaked.");
    }

    private sealed class TrackingWebSocket(Action? onSend = null) : WebSocket
    {
        private readonly Queue<byte[]> _incoming = new();
        private WebSocketState _state = WebSocketState.Open;

        public bool WasDisposed { get; private set; }

        public override WebSocketCloseStatus? CloseStatus => null;

        public override string? CloseStatusDescription => null;

        public override WebSocketState State => _state;

        public override string? SubProtocol => null;

        public void EnqueueHandshake()
            => _incoming.Enqueue(Encoding.UTF8.GetBytes("""{"type":"status","status":"connected","sessionId":"00000000-0000-0000-0000-000000000001"}"""));

        public override void Abort() => _state = WebSocketState.Aborted;

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.CloseSent;
            return Task.CompletedTask;
        }

        public override void Dispose()
        {
            WasDisposed = true;
            _state = WebSocketState.Closed;
        }

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (_incoming.TryDequeue(out var bytes))
            {
                bytes.CopyTo(buffer.AsSpan());
                return Task.FromResult(new WebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, endOfMessage: true));
            }

            return Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith<WebSocketReceiveResult>(
                _ => throw new OperationCanceledException(cancellationToken),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
        {
            onSend?.Invoke();
            return Task.CompletedTask;
        }
    }

    private sealed class BlockingReceiveWebSocket(
        TaskCompletionSource receiveEntered,
        TaskCompletionSource releaseReceive) : WebSocket
    {
        private bool _handshakeSent;
        private WebSocketState _state = WebSocketState.Open;

        public bool WasDisposed { get; private set; }

        public override WebSocketCloseStatus? CloseStatus => null;

        public override string? CloseStatusDescription => null;

        public override WebSocketState State => _state;

        public override string? SubProtocol => null;

        public void EnqueueHandshake() => _handshakeSent = false;

        public override void Abort() => _state = WebSocketState.Aborted;

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.CloseSent;
            return Task.CompletedTask;
        }

        public override void Dispose()
        {
            WasDisposed = true;
            _state = WebSocketState.Closed;
        }

        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (!_handshakeSent)
            {
                _handshakeSent = true;
                var bytes = Encoding.UTF8.GetBytes("""{"type":"status","status":"connected","sessionId":"00000000-0000-0000-0000-000000000001"}""");
                bytes.CopyTo(buffer.AsSpan());
                return new WebSocketReceiveResult(bytes.Length, WebSocketMessageType.Text, endOfMessage: true);
            }

            receiveEntered.TrySetResult();
            await releaseReceive.Task.ConfigureAwait(false);
            throw new OperationCanceledException();
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
