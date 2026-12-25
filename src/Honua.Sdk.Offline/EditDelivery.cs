// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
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

    public const int HttpForbidden = 403;
    public const int HttpLocked = 423;

    // Without an answer about the edit, the failure says nothing about it, however often it happens.
    public static bool IsAnswered(Exception exception)
        => exception is HonuaException answer
            && !ReportsAnEarlierRequest(answer)
            && (answer.HttpStatus is HttpLocked || ReportsTheEdit(answer));

    // A conflict about the whole request means that an earlier request with its key still runs or has an unknown outcome.
    private static bool ReportsAnEarlierRequest(HonuaException answer) => answer.FailureKind == HonuaFailureKind.Conflict;

    private static bool ReportsTheEdit(HonuaException answer)
        => answer is { HttpStatus: >= 200 and < 300, FailureReceipt.ProtocolCode: not null }
            && !answer.IsAuthFailure
            && (ReadCode(answer) is not { } code || !IsOutage(code));

    public static bool IsAnswered(FeatureEditError? error)
        => error switch
        {
            null => true,
            { NotSent: true } or { Unanswered: true } => false,
            { Code: { } code } => code == HttpForbidden || !IsOutage(code),
            _ => true,
        };

    // The server, a proxy or the sign-in did not let the request through. A network can redirect to its sign-in page.
    public static bool IsOutage(int code) => code is (>= 300 and < 400) or 401 or 403 or 407 or 408 or 429 or 498 or 499 or (>= 500 and < 600);

    public static bool IsOutage(HonuaException exception)
        => exception.IsAuthFailure || exception is { HttpStatus: { } status } && IsOutage(status);

    public static int? ReadCode(HonuaException exception)
        => exception is { HttpStatus: >= 200 and < 300, FailureReceipt.ProtocolCode: { } protocolCode }
            && int.TryParse(protocolCode, CultureInfo.InvariantCulture, out var code) ? code : null;

    // The failure of the last attempt can hide an earlier attempt of the same request whose reply was lost.
    public static bool MayBeApplied(Exception exception)
        => exception is HonuaException { WriteMayHaveCommitted: true } || !WasNotApplied(exception);

    public static bool WasNotApplied(Exception? exception)
        => exception switch
        {
            null => false,
            FeatureEditCanceledException canceled => NothingWasSent(canceled.Response),
            HonuaException { HttpStatus: { } status } answered
                => IsRefusal(status) || (status < 300 && answered.IsAuthFailure),
            HonuaException { IsAuthFailure: true } or HonuaException { MachineCode: RequestsArePaused } => true,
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

    // A gateway or a server can give any of these after the edit was stored.
    public static bool MayFollowCommit(int status) => status is 408 or (>= 500 and < 600 and not 501 and not 503);

    private static bool IsRefusal(int status) => status >= 300 && !MayFollowCommit(status);
}
