// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using System.Text;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal readonly record struct ReceivedWebSocketMessage(
    bool IsClose,
    string? Text,
    WebSocketCloseStatus? CloseStatus,
    string? CloseStatusDescription);

internal static class FeatureStreamFrameReader
{
    public static async Task<ReceivedWebSocketMessage> ReadTextMessageAsync(
        Func<ArraySegment<byte>, CancellationToken, Task<WebSocketReceiveResult>> receive,
        HonuaFeatureStreamClientOptions options,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[options.ReceiveBufferBytes];
        using var payload = new MemoryStream();

        while (true)
        {
            var result = await receive(buffer, cancellationToken).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return new ReceivedWebSocketMessage(true, null, result.CloseStatus, result.CloseStatusDescription);
            }

            if (result.MessageType != WebSocketMessageType.Text)
            {
                if (result.EndOfMessage)
                {
                    return new ReceivedWebSocketMessage(false, null, null, null);
                }

                continue;
            }

            EnsureWithinMessageLimit(payload.Length, result.Count, options.MaxMessageBytes);
            await payload.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken).ConfigureAwait(false);
            if (result.EndOfMessage)
            {
                var text = Encoding.UTF8.GetString(payload.GetBuffer(), 0, (int)payload.Length);
                return new ReceivedWebSocketMessage(false, text, null, null);
            }
        }
    }

    private static void EnsureWithinMessageLimit(long currentBytes, int incomingBytes, int maxBytes)
    {
        if (currentBytes + incomingBytes > maxBytes)
        {
            throw new HonuaFeatureStreamException(
                $"Incoming WebSocket message exceeded the configured limit of {maxBytes} bytes.",
                "message-too-large");
        }
    }
}
