// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Honua.Sdk.Internal.Http;

internal sealed class HonuaRequestGuardHandler(IHonuaClientOptions options) : DelegatingHandler
{
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var limits = new RequestLimits(request, RequestTimeouts.Of(options));
        return limits.Send(
            token =>
            {
                try
                {
                    return base.Send(request, token);
                }
                catch (Exception ex) when (IsRejection(ex))
                {
                    throw Translate(ex, limits, cancellationToken);
                }
            },
            cancellationToken);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var limits = new RequestLimits(request, RequestTimeouts.Of(options));
        return limits.SendAsync(
            async token =>
            {
                try
                {
                    return await base.SendAsync(request, token).ConfigureAwait(false);
                }
                catch (Exception ex) when (IsRejection(ex))
                {
                    throw Translate(ex, limits, cancellationToken);
                }
            },
            cancellationToken);
    }

    private static bool IsRejection(Exception exception) => exception is TimeoutRejectedException or BrokenCircuitException;

    private static Exception Translate(Exception exception, RequestLimits limits, CancellationToken callerToken) => exception switch
    {
        _ when callerToken.IsCancellationRequested => limits.Translate(exception, answered: false, callerToken),
        TimeoutRejectedException attempt => limits.Expired(attempt, answered: false, attempt.Timeout),
        BrokenCircuitException open => limits.Paused(open),
        _ => throw new ArgumentOutOfRangeException(nameof(exception)),
    };
}
