// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Sockets;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Polly;
using Polly.Timeout;

namespace Honua.Sdk.Offline;

internal static class EditDelivery
{
    // The client stops sending for a while after too many failures.
    private const string RequestsArePaused = "circuit_open";

    public static bool WasNotApplied(Exception? exception)
        => exception switch
        {
            null => false,
            FeatureEditCanceledException canceled => NothingWasSent(canceled.Response),
            HonuaException { HttpStatus: { } status } answered
                => IsRefusal(status) || (status < 300 && answered.FailureKind == HonuaFailureKind.Authentication),
            HonuaException { FailureKind: HonuaFailureKind.Authentication } or HonuaException { MachineCode: RequestsArePaused } => true,
            ExecutionRejectedException and not TimeoutRejectedException => true,
            HttpRequestException
            {
                HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError
                    or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError
            } => true,
            SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostNotFound } => true,
            _ => WasNotApplied(exception.InnerException),
        };

    private static bool NothingWasSent(FeatureEditResponse response)
        => response.AddResults.Concat(response.UpdateResults).Concat(response.DeleteResults)
            .All(result => result.Outcome == FeatureEditOutcome.NotSent);

    // 408, 500, 502 and 504 can follow a commit.
    private static bool IsRefusal(int status) => status is (>= 300 and < 500 and not 408) or 501 or 503;
}
