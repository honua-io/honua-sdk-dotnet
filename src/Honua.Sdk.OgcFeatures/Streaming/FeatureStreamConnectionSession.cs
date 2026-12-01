// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal sealed class FeatureStreamConnectionSession : IAsyncDisposable, IDisposable
{
    private readonly WebSocket _socket;
    private readonly HonuaFeatureStreamClientOptions _options;
    private readonly FeatureStreamSubscriptionRouter _router = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentQueue<TaskCompletionSource<FeatureStreamHeartbeat>> _heartbeatWaiters = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource<bool>> _unsubscribeWaiters = new(StringComparer.Ordinal);
    private readonly Task _receiveLoopTask;
    private volatile Exception? _terminalError;
    private volatile string? _lastResumeToken;
    private long _lastSequenceNumber = -1;
    private int _disposed;

    private FeatureStreamConnectionSession(
        WebSocket socket,
        HonuaFeatureStreamClientOptions options,
        FeatureStreamConnection connection)
    {
        _socket = socket;
        _options = options;
        ConnectionId = connection.ConnectionId;
        ConnectedAt = connection.ConnectedAt;
        _lastResumeToken = connection.ResumeToken;
        if (connection.LastSequenceNumber.HasValue)
        {
            _lastSequenceNumber = connection.LastSequenceNumber.Value;
        }

        _receiveLoopTask = Task.Run(() => RunReceiveLoopAsync(_cts.Token));
    }

    public string ConnectionId { get; }

    public DateTimeOffset ConnectedAt { get; }

    public string? LastResumeToken => _lastResumeToken;

    public long? LastSequenceNumber => Interlocked.Read(ref _lastSequenceNumber) is var value and >= 0 ? value : null;

    public bool IsHealthy => _terminalError is null && _socket.State == WebSocketState.Open && Volatile.Read(ref _disposed) == 0;

    public bool IsFatalProtocolError => _terminalError is HonuaFeatureStreamException { ErrorCode: "message-too-large" };

    public static async Task<FeatureStreamConnectionSession> OpenAsync(
        WebSocket socket,
        HonuaFeatureStreamClientOptions options,
        CancellationToken cancellationToken)
    {
        var received = await FeatureStreamFrameReader
            .ReadTextMessageAsync(socket, options, cancellationToken)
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
        => new()
        {
            ConnectionId = ConnectionId,
            State = IsHealthy ? FeatureStreamConnectionState.Connected : FeatureStreamConnectionState.Closed,
            ConnectedAt = ConnectedAt,
            ResumeToken = LastResumeToken,
            LastSequenceNumber = LastSequenceNumber,
        };

    public ChannelReader<FeatureStreamEvent> RegisterSubscription(
        string subscriptionId,
        FeatureStreamBackpressureOptions backpressure)
        => _router.Register(subscriptionId, backpressure, _terminalError);

    public void UnregisterLocalSubscription(string subscriptionId)
        => _router.Unregister(subscriptionId);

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

    public async Task<FeatureStreamHeartbeat> PingAsync(CancellationToken cancellationToken)
    {
        var waiter = new TaskCompletionSource<FeatureStreamHeartbeat>(TaskCreationOptions.RunContinuationsAsynchronously);
        _heartbeatWaiters.Enqueue(waiter);

        await SendControlFrameAsync(FeatureStreamWireTranslator.CreatePingControlFrame(), cancellationToken)
            .ConfigureAwait(false);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.HeartbeatTimeout);
        using var reg = timeoutCts.Token.Register(() => waiter.TrySetCanceled(timeoutCts.Token));

        try
        {
            return await waiter.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HonuaFeatureStreamException(
                "Timed out waiting for a feature stream heartbeat acknowledgment.",
                "heartbeat-timeout");
        }
    }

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

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_options.HeartbeatTimeout);
            using var reg = timeoutCts.Token.Register(() => waiter.TrySetCanceled(timeoutCts.Token));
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
            await _receiveLoopTask.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or HonuaFeatureStreamException or ObjectDisposedException)
        {
            // Receive loop exited during disposal.
        }

        _router.CompleteAll(null);
        _socket.Dispose();
        _sendLock.Dispose();
        _cts.Dispose();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cts.Cancel();
        _socket.Abort();
        _router.CompleteAll(null);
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
                    .ReadTextMessageAsync(_socket, _options, cancellationToken)
                    .ConfigureAwait(false);

                if (received.IsClose)
                {
                    HandleRemoteClose(received);
                    return;
                }

                if (!string.IsNullOrWhiteSpace(received.Text))
                {
                    await DispatchJsonFrameAsync(received.Text, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _router.CompleteAll(null);
        }
        catch (HonuaFeatureStreamException ex)
        {
            _socket.Abort();
            FailSession(ex);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or ObjectDisposedException or JsonException)
        {
            FailSession(new HonuaFeatureStreamException("Feature stream connection interrupted.", "connection-lost", ex));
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
            RecordProgress(item);
            ResolvePendingControlWaiters(item);
            await _router.RouteAsync(item, cancellationToken).ConfigureAwait(false);
        }
    }

    private void RecordProgress(FeatureStreamEvent item)
    {
        if (!string.IsNullOrWhiteSpace(item.ResumeToken))
        {
            _lastResumeToken = item.ResumeToken;
        }

        if (item.SequenceNumber.HasValue)
        {
            Interlocked.Exchange(ref _lastSequenceNumber, item.SequenceNumber.Value);
        }
    }

    private void ResolvePendingControlWaiters(FeatureStreamEvent item)
    {
        if (item.Kind == FeatureStreamEventKind.Heartbeat && _heartbeatWaiters.TryDequeue(out var heartbeatWaiter))
        {
            heartbeatWaiter.TrySetResult(new FeatureStreamHeartbeat
            {
                ConnectionId = ConnectionId,
                Timestamp = item.Timestamp,
                ResumeToken = LastResumeToken,
                LastSequenceNumber = LastSequenceNumber,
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
        _terminalError = error;
        while (_heartbeatWaiters.TryDequeue(out var heartbeatWaiter))
        {
            heartbeatWaiter.TrySetException(error);
        }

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
        if (_socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        try
        {
            using var closeCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Client closed", closeCts.Token)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException)
        {
            _socket.Abort();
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
