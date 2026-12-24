// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    // The server applies an edit with a key once and repeats its answer, so the client can send it again.
    private async Task<TResult> ExecuteEditAsync<TProtoResponse, TResult>(
        UnaryRpcSpec<TProtoResponse, TResult> spec, string? idempotencyKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return await ExecuteUnaryAsync(spec, cancellationToken).ConfigureAwait(false);
        }

        var deadline = CreateDeadline();
        var attempts = _options.EnableRetry ? _options.MaxRetryAttempts : 1;
        var mayHaveCommitted = false;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await ExecuteUnaryAsync(spec, deadline, cancellationToken).ConfigureAwait(false);
            }
            catch (HonuaGrpcException failure)
            {
                mayHaveCommitted |= failure.WriteMayHaveCommitted;
                var delay = failure.RetryAfter ?? HonuaGrpcClientSupport.RetryDelay(attempt);
                if (attempt == attempts || !IsTransient(failure) || delay >= deadline - DateTime.UtcNow)
                {
                    throw mayHaveCommitted && !failure.WriteMayHaveCommitted ? failure.AfterPossibleCommit() : failure;
                }

                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            catch (HonuaHttpException signInFailure) when (mayHaveCommitted)
            {
                throw signInFailure.AfterPossibleCommit();
            }
        }
    }

    private static bool IsTransient(HonuaGrpcException failure)
        => failure.FailureKind == HonuaFailureKind.Transport || (failure.StatusCode == StatusCode.Unavailable && failure.Retryable);
}
