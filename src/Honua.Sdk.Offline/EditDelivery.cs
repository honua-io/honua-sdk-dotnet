// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.Sockets;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Offline;

internal static class EditDelivery
{
    public static bool WasNotApplied(Exception exception)
        => exception is HonuaException { HttpStatus: { } status } answered
            ? IsRefusal(status) || answered.FailureKind == HonuaFailureKind.Authentication
            : FailedToConnect(exception);

    // 408, 500, 502 and 504 can follow a commit.
    private static bool IsRefusal(int status) => status is (>= 300 and < 500 and not 408) or 503;

    private static bool FailedToConnect(Exception? exception)
        => exception switch
        {
            null => false,
            HttpRequestException
            {
                HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError
                    or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError
            } => true,
            SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostNotFound } => true,
            _ => FailedToConnect(exception.InnerException),
        };
}
