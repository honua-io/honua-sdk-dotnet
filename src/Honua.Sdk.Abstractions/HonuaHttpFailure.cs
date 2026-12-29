// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions;

/// <summary>What is known about a failed REST request.</summary>
public sealed record HonuaHttpFailure
{
    /// <summary>HTTP status of the response that reported the failure; leave null when no response did.</summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>Raw response body, when one was read.</summary>
    public string? ResponseBody { get; init; }

    /// <summary>Normalized receipt; derived from the status and body when null.</summary>
    public HonuaFailureReceipt? Receipt { get; init; }

    /// <summary>The exception that caused the failure, if any.</summary>
    public Exception? InnerException { get; init; }

    internal static HonuaHttpFailure FromResponse(HttpResponseMessage response, string? body, int? protocolCode = null) => new()
    {
        StatusCode = response.StatusCode,
        ResponseBody = body,
        Receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body, protocolCode),
    };

    internal static HonuaHttpFailure FromOwsResponse(HttpResponseMessage response, string? body, string? exceptionCode) => new()
    {
        StatusCode = response.StatusCode,
        ResponseBody = body,
        Receipt = HonuaFailureReceiptFactory.FromOwsResponse(response, body, exceptionCode),
    };

    internal static HonuaHttpFailure InvalidResponse(string? body = null, Exception? innerException = null) => new()
    {
        ResponseBody = body,
        Receipt = HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.InvalidResponse),
        InnerException = innerException,
    };

    internal static HonuaHttpFailure ResponseTooLarge(HttpResponseMessage response) => response.IsSuccessStatusCode
        ? FromClient(HonuaFailureKind.InvalidResponse, "response_too_large").ForRequest(response.RequestMessage)
        : FromResponse(response, body: null);

    internal static HonuaHttpFailure FromClient(HonuaFailureKind kind, string code) => new()
    {
        Receipt = HonuaFailureReceiptFactory.FromClientFailure(kind, code),
    };

    internal static HonuaHttpFailure JobMayStillRun(Exception? innerException) =>
        FromClient(HonuaFailureKind.Timeout, "wait_timeout").WithUnknownWriteOutcome() with { InnerException = innerException };

    internal static HonuaHttpFailure FromException(HonuaHttpException exception) => new()
    {
        StatusCode = exception.StatusCode,
        ResponseBody = exception.ResponseBody,
        Receipt = exception.FailureReceipt,
        InnerException = exception,
    };

    internal static HonuaHttpFailure FromCause(Exception cause) => cause switch
    {
        HonuaHttpException failed => FromException(failed),
        HonuaException failed => new() { Receipt = failed.FailureReceipt, InnerException = failed },
        HttpRequestException or IOException or TimeoutException or OperationCanceledException => FromTransport(cause),
        _ => new() { InnerException = cause },
    };

    internal static HonuaHttpFailure FromTimeout(Exception exception, HttpRequestMessage? request = null) =>
        new HonuaHttpFailure
        {
            Receipt = HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Timeout),
            InnerException = exception,
        }.ForRequest(request);

    internal static HonuaHttpFailure FromTransport(Exception exception, HttpRequestMessage? request = null)
    {
        if (exception is TimeoutException or OperationCanceledException)
        {
            return FromTimeout(exception, request);
        }

        var status = (exception as HttpRequestException)?.StatusCode;
        var failure = new HonuaHttpFailure
        {
            StatusCode = status,
            Receipt = HonuaFailureReceiptFactory.FromTransportFailure((int?)status),
            InnerException = exception,
        };
        var mayHaveCommitted = status is { } answer
            ? HttpWriteOutcome.MayHaveCommitted(request, (int)answer)
            : !NeverReachedServer(exception) && HttpWriteOutcome.IsWrite(request);
        return mayHaveCommitted ? failure.WithUnknownWriteOutcome() : failure.AfterEarlierAttempts(request);
    }

    internal static HonuaHttpFailure FromSignIn(Exception exception, HttpRequestMessage? request = null) => new HonuaHttpFailure
    {
        Receipt = HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Authentication, "sign_in_failed") with { Retryable = true },
        InnerException = exception,
    }.ForRequest(request);

    internal static bool NeverReachedServer(Exception exception) => exception is HttpRequestException
    {
        HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError
    };

    internal HonuaHttpFailure WithUnknownWriteOutcome() =>
        this with { Receipt = Receipt! with { WriteMayHaveCommitted = true } };

    // The client sends an edit with an idempotency key again, and only the last failure is reported.
    internal HonuaHttpFailure AfterEarlierAttempts(HttpRequestMessage? request) =>
        HttpWriteOutcome.EarlierReplyWasLost(request) ? WithUnknownWriteOutcome() : this;

    internal HonuaHttpFailure ForRequest(HttpRequestMessage? request) =>
        HttpWriteOutcome.IsWrite(request) ? WithUnknownWriteOutcome() : this;
}
