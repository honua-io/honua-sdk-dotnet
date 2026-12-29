// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions;

/// <summary>A REST request that failed: the server refused it, sent an unreadable answer, or never answered.</summary>
public class HonuaHttpException : HonuaException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaHttpException()
        : this("The HTTP request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaHttpException(string message)
        : this(message, new HonuaHttpFailure())
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaHttpException(string message, Exception innerException)
        : this(message, HonuaHttpFailure.FromCause(innerException))
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaHttpException(string message, HonuaHttpFailure failure)
        : base(message, (failure ?? throw new ArgumentNullException(nameof(failure))).InnerException)
    {
        StatusCode = failure.StatusCode;
        ResponseBody = failure.ResponseBody;
        FailureReceipt = failure.Receipt ?? CreateReceipt(failure);
    }

    /// <summary>HTTP status of the response that reported the failure, or null when no response did.</summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>Numeric form of <see cref="StatusCode"/>.</summary>
    public sealed override int? HttpStatus => (int?)StatusCode;

    /// <summary>Raw response body, when one was read.</summary>
    public string? ResponseBody { get; }

    /// <summary>Normalized machine failure receipt.</summary>
    public sealed override HonuaFailureReceipt FailureReceipt { get; }

    /// <summary>The RFC 7807 problem document the server returned, its status and message when the body held none, or null without a response.</summary>
    public override HonuaProblemDetails? ProblemDetails =>
        HonuaProblemDetailsParser.TryParse(ResponseBody, out HonuaProblemDetails? problem) && problem is not null
            ? problem with { Status = problem.Status ?? HttpStatus }
            : StatusCode is null ? null : new HonuaProblemDetails { Status = HttpStatus, Detail = Message };

    internal HonuaHttpException AfterPossibleCommit() => new(Message, new HonuaHttpFailure
    {
        StatusCode = StatusCode,
        ResponseBody = ResponseBody,
        Receipt = FailureReceipt with { WriteMayHaveCommitted = true },
        InnerException = this,
    });

    private static HonuaFailureReceipt CreateReceipt(HonuaHttpFailure failure) =>
        failure.StatusCode is { } status
            ? HonuaFailureReceiptFactory.FromHttpStatus((int)status, failure.ResponseBody)
            : HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Unknown, "http_request_failed");
}
