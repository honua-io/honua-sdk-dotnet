// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal sealed class FeatureStreamConnectionSession : IAsyncDisposable, IDisposable
{
    internal static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    internal const string ReplacedErrorCode = "connection-replaced";

    private readonly WebSocket _socket;
    private readonly HonuaFeatureStreamClientOptions _options;
    private readonly FeatureStreamSubscriptionRouter _router;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly FeatureStreamHeartbeatRequests _heartbeats;
    private readonly ConcurrentDictionary<string, TaskCompletionSource<bool>> _unsubscribeWaiters = new(StringComparer.Ordinal);
    private readonly FeatureStreamLivenessMonitor _liveness;
    private readonly Task _receiveLoopTask;
    private Task _silenceWatchTask = Task.CompletedTask;
    private Exception? _terminalError;
    private int _disposed;
    private int _resourcesDisposed;

    private FeatureStreamConnectionSession(
        WebSocket socket,
        HonuaFeatureStreamClientOptions options,
        FeatureStreamConnection connection)
    {
        _socket = socket;
        _options = options;
        ConnectionId = connection.ConnectionId;
        ConnectedAt = connection.ConnectedAt;
        StartResumeToken = connection.ResumeToken;
        Progress = new FeatureStreamReadProgress(new FeatureStreamPosition(connection.ResumeToken, connection.LastSequenceNumber));
        _router = new FeatureStreamSubscriptionRouter(Progress);

        _heartbeats = new FeatureStreamHeartbeatRequests(options.HeartbeatTimeout, options.Clock);
        _liveness = new FeatureStreamLivenessMonitor(options.HeartbeatTimeout, options.Clock);
        _receiveLoopTask = Task.Run(() => RunReceiveLoopAsync(_cts.Token));
    }

    public string ConnectionId { get; }

    public DateTimeOffset ConnectedAt { get; }

    public string? StartResumeToken { get; }

    public FeatureStreamReadProgress Progress { get; }

    public FeatureStreamPosition LastRead => Progress.Reached;

    public bool IsHealthy => Volatile.Read(ref _terminalError) is null && _socket.State == WebSocketState.Open && Volatile.Read(ref _disposed) == 0;

    public bool IsFatalProtocolError => Volatile.Read(ref _terminalError) is HonuaFeatureStreamException { ErrorCode: "message-too-large" };

    public static async Task<FeatureStreamConnectionSession> OpenAsync(
        WebSocket socket,
        HonuaFeatureStreamClientOptions options,
        CancellationToken cancellationToken)
    {
        var received = await FeatureStreamFrameReader
            .ReadTextMessageAsync(socket.ReceiveAsync, options, cancellationToken)
            .ConfigureAwait(false);

        if (received.IsClose || string.IsNullOrWhiteSpace(received.Text))
        {
            throw new HonuaFeatureStreamException(
                "Feature stream closed before completing the connection handshake.",
                "handshake-closed")
            {
                CloseStatus = received.CloseStatus,
                CloseStatusDescription = received.CloseStatusDescription,
            };
        }

        var connection = ParseHandshakeConnection(received.Text);
        return new FeatureStreamConnectionSession(socket, options, connection);
    }

    public FeatureStreamConnection ToConnectionSnapshot()
    {
        var lastRead = LastRead;
        return new()
        {
            ConnectionId = ConnectionId,
            State = IsHealthy ? FeatureStreamConnectionState.Connected : FeatureStreamConnectionState.Closed,
            ConnectedAt = ConnectedAt,
            ResumeToken = lastRead.ResumeToken,
            LastSequenceNumber = lastRead.SequenceNumber,
        };
    }

    public void StartHeartbeats(TimeSpan? interval)
    {
        var cancellationToken = _cts.Token;
        _silenceWatchTask = Task.Run(() => FailWhenServerIsSilentAsync(interval, cancellationToken), cancellationToken);
    }

    public FeatureStreamSubscriptionBuffer RegisterSubscription(
        string subscriptionId,
        FeatureStreamBackpressureOptions backpressure)
    {
        var buffer = _router.Register(subscriptionId, backpressure);
        if (Volatile.Read(ref _terminalError) is { } error)
        {
            buffer.Complete(error);
        }

        return buffer;
    }

    public void UnregisterLocalSubscription(string subscriptionId, FeatureStreamSubscriptionBuffer buffer)
        => _router.Unregister(subscriptionId, buffer);

    public async Task SendControlFrameAsync(FeatureStreamControlFrame frame, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(frame, FeatureStreamJsonContext.Default.FeatureStreamControlFrame);
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_socket.State != WebSocketState.Open)
            {
                throw new HonuaFeatureStreamException("Feature stream WebSocket is not open.", "connection-closed");
            }

            await _socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public Task<FeatureStreamHeartbeat> PingAsync(CancellationToken cancellationToken)
        => _heartbeats.RequestAsync(SendPingAsync, cancellationToken);

    private Task SendPingAsync(CancellationToken cancellationToken)
        => SendControlFrameAsync(FeatureStreamWireTranslator.CreatePingControlFrame(), cancellationToken);

    public async Task UnsubscribeAsync(string subscriptionId, CancellationToken cancellationToken)
    {
        _router.Unregister(subscriptionId);
        var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _unsubscribeWaiters[subscriptionId] = waiter;

        try
        {
            await SendControlFrameAsync(
                    FeatureStreamWireTranslator.ToUnsubscribeControlFrame(subscriptionId),
                    cancellationToken)
                .ConfigureAwait(false);

            using var timeLimit = new CancellationTokenSource(_options.HeartbeatTimeout, _options.Clock);
            using var limits = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeLimit.Token);
            using var reg = limits.Token.Register(() => waiter.TrySetCanceled(limits.Token));
            await waiter.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HonuaFeatureStreamException(
                $"Timed out waiting for unsubscribe acknowledgment for subscription '{subscriptionId}'.",
                "unsubscribe-timeout")
            {
                SubscriptionId = subscriptionId,
            };
        }
        finally
        {
            _unsubscribeWaiters.TryRemove(subscriptionId, out _);
        }
    }

    public ValueTask ReplaceAsync()
    {
        FailSession(new HonuaFeatureStreamException("Another caller opened a new feature stream connection.", ReplacedErrorCode));
        return DisposeAsync();
    }

    public bool HasReader(string subscriptionId) => _router.Contains(subscriptionId);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _cts.CancelAsync().ConfigureAwait(false);
        await TryCloseGracefullyAsync().ConfigureAwait(false);

        try
        {
            await Task.WhenAll(_receiveLoopTask, _silenceWatchTask).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or HonuaFeatureStreamException or ObjectDisposedException)
        {
            // The background loops exited during disposal.
        }

        _router.CompleteAll(null);
        DisposeResourcesOnce();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cts.Cancel();
        AbortSocket();
        _router.CompleteAll(null);
        var loops = Task.WhenAll(_receiveLoopTask, _silenceWatchTask);
        if (loops.IsCompleted)
        {
            DisposeResourcesOnce();
            return;
        }

        _ = loops.ContinueWith(
            static (task, state) =>
            {
                _ = task.Exception;
                ((FeatureStreamConnectionSession)state!).DisposeResourcesOnce();
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void DisposeResourcesOnce()
    {
        if (Interlocked.Exchange(ref _resourcesDisposed, 1) != 0)
        {
            return;
        }

        _socket.Dispose();
        _sendLock.Dispose();
        _cts.Dispose();
    }

    private async Task RunReceiveLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && _socket.State == WebSocketState.Open)
            {
                var received = await FeatureStreamFrameReader
                    .ReadTextMessageAsync(ReceiveAsync, _options, cancellationToken)
                    .ConfigureAwait(false);

                if (received.IsClose)
                {
                    HandleRemoteClose(received);
                    return;
                }

                if (!string.IsNullOrWhiteSpace(received.Text))
                {
                    await _liveness.PauseWhileAsync(() => DispatchJsonFrameAsync(received.Text, cancellationToken)).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _router.CompleteAll(null);
        }
        catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException && Volatile.Read(ref _terminalError) is not null)
        {
            // The session already failed, and aborting the socket ended this read.
        }
        catch (HonuaFeatureStreamException ex)
        {
            AbortSocket();
            FailSession(ex);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or ObjectDisposedException or JsonException)
        {
            FailSession(new HonuaFeatureStreamException("Feature stream connection interrupted.", "connection-lost", ex));
        }
    }

    private async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
    {
        var result = await _socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
        _liveness.DataReceived();
        return result;
    }

    private async Task FailWhenServerIsSilentAsync(TimeSpan? pingInterval, CancellationToken cancellationToken)
    {
        await _liveness.WaitForSilenceAsync(pingInterval, () => TrySendPingAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        FailSession(new HonuaFeatureStreamException(
            $"The feature stream server sent nothing for {_options.HeartbeatTimeout.TotalSeconds:0.###} seconds.",
            "heartbeat-timeout"));
        AbortSocket();
    }

    private void AbortSocket()
    {
        try
        {
            _socket.Abort();
        }
        catch (ObjectDisposedException)
        {
            // Disposal already closed the socket.
        }
    }

    private async Task TrySendPingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SendPingAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or HonuaFeatureStreamException or ObjectDisposedException)
        {
            // The receive loop or the silence timeout reports a broken connection.
        }
    }

    private void HandleRemoteClose(ReceivedWebSocketMessage received)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            _router.CompleteAll(null);
            return;
        }

        FailSession(new HonuaFeatureStreamException(
            $"Feature stream closed by server ({received.CloseStatus?.ToString() ?? "unknown"}).",
            "connection-closed")
        {
            CloseStatus = received.CloseStatus,
            CloseStatusDescription = received.CloseStatusDescription,
        });
    }

    private async Task DispatchJsonFrameAsync(string json, CancellationToken cancellationToken)
    {
        var events = FeatureStreamWireTranslator.TranslateIncomingFrame(json, ConnectionId);
        foreach (var item in events)
        {
            _router.RecordReceipt(item);
            ResolvePendingControlWaiters(item);
            await _router.RouteAsync(item, cancellationToken).ConfigureAwait(false);
        }
    }

    private void ResolvePendingControlWaiters(FeatureStreamEvent item)
    {
        if (item.Kind == FeatureStreamEventKind.Heartbeat)
        {
            var lastRead = LastRead;
            _heartbeats.Answer(new FeatureStreamHeartbeat
            {
                ConnectionId = ConnectionId,
                Timestamp = item.Timestamp,
                ResumeToken = lastRead.ResumeToken,
                LastSequenceNumber = lastRead.SequenceNumber,
            });
        }

        if (item.Kind == FeatureStreamEventKind.Unsubscribed &&
            _unsubscribeWaiters.TryRemove(item.SubscriptionId, out var unsubWaiter))
        {
            unsubWaiter.TrySetResult(true);
        }

        if (item.Kind == FeatureStreamEventKind.Error &&
            _unsubscribeWaiters.TryRemove(item.SubscriptionId, out var failedUnsub))
        {
            failedUnsub.TrySetException(new HonuaFeatureStreamException(
                item.Error?.Message ?? "Unsubscribe failed.",
                item.Error?.Details)
            {
                SubscriptionId = item.SubscriptionId,
            });
        }
    }

    private void FailSession(Exception error)
    {
        if (Interlocked.CompareExchange(ref _terminalError, error, null) is not null)
        {
            return;
        }

        _heartbeats.Fail(error);
        foreach (var (key, _) in _unsubscribeWaiters)
        {
            if (_unsubscribeWaiters.TryRemove(key, out var unsubWaiter))
            {
                unsubWaiter.TrySetException(error);
            }
        }

        _router.CompleteAll(error);
    }

    private async Task TryCloseGracefullyAsync()
    {
        try
        {
            using var closeCts = new CancellationTokenSource(CloseTimeout, _options.Clock);
            await _sendLock.WaitAsync(closeCts.Token).ConfigureAwait(false);
            try
            {
                if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Client closed", closeCts.Token)
                        .ConfigureAwait(false);
                }
            }
            finally
            {
                _sendLock.Release();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException)
        {
            AbortSocket();
        }
    }

    private static FeatureStreamConnection ParseHandshakeConnection(string json)
    {
        var status = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireStatusFrame);
        if (status is not null && string.Equals(status.Status, "connected", StringComparison.OrdinalIgnoreCase))
        {
            return new FeatureStreamConnection
            {
                ConnectionId = status.SessionId?.ToString() ?? Guid.NewGuid().ToString("N"),
                State = FeatureStreamConnectionState.Connected,
                ConnectedAt = status.Timestamp == default ? DateTimeOffset.UtcNow : status.Timestamp,
                ResumeToken = status.Cursor.HasValue ? FeatureStreamWireTranslator.FormatCursor(status.Cursor.Value) : null,
                LastSequenceNumber = status.Cursor,
            };
        }

        var error = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireErrorFrame);
        var message = error?.Message ?? status?.Message ?? "Feature stream server rejected the WebSocket connection.";
        throw new HonuaFeatureStreamException(message, error?.Code ?? "handshake-failed");
    }
}
