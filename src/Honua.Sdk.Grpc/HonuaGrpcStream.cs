// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;

namespace Honua.Sdk.Grpc;

internal static class HonuaGrpcStream
{
    public static async Task<TMessage?> ReadNextAsync<TMessage>(
        AsyncServerStreamingCall<TMessage> stream, HonuaGrpcCall call, CancellationToken cancellationToken)
        where TMessage : class
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        silence.CancelAfter(call.Options.Timeout);
        try
        {
            return await stream.ResponseStream.MoveNext(silence.Token).ConfigureAwait(false)
                ? stream.ResponseStream.Current
                : null;
        }
        catch (Exception ex) when (ex is RpcException { StatusCode: StatusCode.Cancelled } or OperationCanceledException
            && silence.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw HonuaGrpcFailures.Silence(ex, call);
        }
        catch (RpcException ex)
        {
            throw await HonuaGrpcFailures.TranslateAsync(ex, call, stream.ResponseHeadersAsync, cancellationToken).ConfigureAwait(false);
        }
    }
}
