// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Coverages.Exceptions;

/// <summary>Structured error metadata attached to <see cref="HonuaWcsException"/>.</summary>
public sealed record HonuaWcsErrorDetails
{
    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; init; }

    /// <summary>OGC ExceptionReport code, if present.</summary>
    public string? ExceptionCode { get; init; }

    /// <summary>OGC ExceptionReport locator identifying the offending parameter, if present.</summary>
    public string? Locator { get; init; }

    /// <summary>Inner exception that caused the failure, if any.</summary>
    public Exception? InnerException { get; init; }

    internal HonuaFailureReceipt? FailureReceipt { get; init; }
}

/// <summary>Exception thrown when an OGC WCS 2.0 request fails.</summary>
public sealed class HonuaWcsException : HonuaException
{
    /// <summary>Initializes a new instance of <see cref="HonuaWcsException"/>.</summary>
    public HonuaWcsException()
        : this(HttpStatusCode.InternalServerError, "WCS request failed.")
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaWcsException"/> with a message.</summary>
    public HonuaWcsException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaWcsException"/> with a message and inner exception.</summary>
    public HonuaWcsException(string message, Exception innerException)
        : this(HttpStatusCode.InternalServerError, message, new HonuaWcsErrorDetails { InnerException = innerException })
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaWcsException"/> with HTTP status and optional details.</summary>
    public HonuaWcsException(
        HttpStatusCode statusCode,
        string message,
        HonuaWcsErrorDetails? details = null)
        : base(message, details?.InnerException)
    {
        StatusCode = statusCode;
        ResponseBody = details?.ResponseBody;
        ExceptionCode = details?.ExceptionCode;
        Locator = details?.Locator;
        FailureReceipt = details?.FailureReceipt
            ?? HonuaFailureReceiptFactory.FromOwsStatus((int)statusCode, details?.ResponseBody, details?.ExceptionCode);
    }

    /// <summary>HTTP status code returned by the server.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code for this failure.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>Normalized machine failure receipt captured from the WCS response.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; }

    /// <summary>RFC 7807 problem details synthesized from this failure.</summary>
    public override HonuaProblemDetails? ProblemDetails =>
        new HonuaProblemDetails
        {
            Status = (int)StatusCode,
            Title = ExceptionCode,
            Detail = Message,
        };

    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; }

    /// <summary>OGC exception code from the ExceptionReport, if present.</summary>
    public string? ExceptionCode { get; }

    /// <summary>OGC ExceptionReport locator identifying the offending request parameter, if present.</summary>
    public string? Locator { get; }
}
