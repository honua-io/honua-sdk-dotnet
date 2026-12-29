// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace Honua.Sdk.OgcFeatures.Tests.Streaming;

internal sealed class FakeFeatureStreamWebSocket : WebSocket
{
    private readonly Channel<IncomingChunk> _incoming = Channel.CreateUnbounded<IncomingChunk>();
    private readonly ConcurrentQueue<string> _sentMessages = new();
    private readonly Func<string, FakeFeatureStreamWebSocket, Task>? _onClientMessage;
    private WebSocketState _state = WebSocketState.Open;
    private WebSocketCloseStatus? _closeStatus;
    private string? _closeStatusDescription;
    private int _sendsInFlight;
    private int _framesQueued;
    private int _framesRequested;

    public FakeFeatureStreamWebSocket(Func<string, FakeFeatureStreamWebSocket, Task>? onClientMessage = null)
    {
        _onClientMessage = onClientMessage;
    }

    public IReadOnlyList<string> SentMessages => _sentMessages.ToArray();

    // The client asks for a frame only after it handled the one before.
    public bool EveryFrameWasHandled => Volatile.Read(ref _framesRequested) > Volatile.Read(ref _framesQueued);

    public override WebSocketCloseStatus? CloseStatus => _closeStatus;

    public override string? CloseStatusDescription => _closeStatusDescription;

    public override WebSocketState State => _state;

    public override string? SubProtocol => null;

    public void EnqueueText(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Enqueue(new IncomingChunk(bytes, WebSocketMessageType.Text, EndOfMessage: true, null, null, null));
    }

    public void EnqueueFragmentedText(params string[] chunks)
    {
        for (var i = 0; i < chunks.Length; i++)
        {
            var bytes = Encoding.UTF8.GetBytes(chunks[i]);
            Enqueue(new IncomingChunk(
                bytes,
                WebSocketMessageType.Text,
                EndOfMessage: i == chunks.Length - 1,
                null,
                null,
                null));
        }
    }

    public void EnqueueBinary(byte[] payload)
    {
        Enqueue(new IncomingChunk(payload, WebSocketMessageType.Binary, EndOfMessage: true, null, null, null));
    }

    public void EnqueueClose(WebSocketCloseStatus status, string description)
    {
        Enqueue(new IncomingChunk([], WebSocketMessageType.Close, EndOfMessage: true, status, description, null));
    }

    public void EnqueueError(Exception exception)
    {
        Enqueue(new IncomingChunk([], WebSocketMessageType.Text, EndOfMessage: true, null, null, exception));
    }

    private void Enqueue(IncomingChunk chunk)
    {
        Interlocked.Increment(ref _framesQueued);
        _incoming.Writer.TryWrite(chunk);
    }

    public override void Abort()
    {
        _state = WebSocketState.Aborted;
        _incoming.Writer.TryComplete();
    }

    public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
    {
        _closeStatus = closeStatus;
        _closeStatusDescription = statusDescription;
        _state = WebSocketState.Closed;
        _incoming.Writer.TryComplete();
        return Task.CompletedTask;
    }

    public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _sendsInFlight) > 0)
        {
            throw new InvalidOperationException("There is already one outstanding SendAsync call for this WebSocket.");
        }

        _closeStatus = closeStatus;
        _closeStatusDescription = statusDescription;
        _state = WebSocketState.CloseSent;
        return Task.CompletedTask;
    }

    public override void Dispose()
    {
        if (_state is WebSocketState.Open or WebSocketState.CloseReceived or WebSocketState.CloseSent)
        {
            _state = WebSocketState.Closed;
        }

        _incoming.Writer.TryComplete();
    }

    public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _framesRequested);
        var chunk = await _incoming.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (chunk.Error is not null)
        {
            _state = WebSocketState.Aborted;
            throw chunk.Error;
        }

        if (chunk.MessageType == WebSocketMessageType.Close)
        {
            _closeStatus = chunk.CloseStatus;
            _closeStatusDescription = chunk.CloseStatusDescription;
            _state = WebSocketState.CloseReceived;
            return new WebSocketReceiveResult(0, WebSocketMessageType.Close, endOfMessage: true, chunk.CloseStatus, chunk.CloseStatusDescription);
        }

        var count = Math.Min(chunk.Bytes.Length, buffer.Count);
        Buffer.BlockCopy(chunk.Bytes, 0, buffer.Array!, buffer.Offset, count);
        return new WebSocketReceiveResult(count, chunk.MessageType, chunk.EndOfMessage);
    }

    public override async Task SendAsync(
        ArraySegment<byte> buffer,
        WebSocketMessageType messageType,
        bool endOfMessage,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_state != WebSocketState.Open)
        {
            throw new WebSocketException("Socket is not open.");
        }

        var text = Encoding.UTF8.GetString(buffer.Array!, buffer.Offset, buffer.Count);
        _sentMessages.Enqueue(text);
        if (_onClientMessage is not null)
        {
            Interlocked.Increment(ref _sendsInFlight);
            try
            {
                await _onClientMessage(text, this).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref _sendsInFlight);
            }
        }
    }

    private sealed record IncomingChunk(
        byte[] Bytes,
        WebSocketMessageType MessageType,
        bool EndOfMessage,
        WebSocketCloseStatus? CloseStatus,
        string? CloseStatusDescription,
        Exception? Error);
}
