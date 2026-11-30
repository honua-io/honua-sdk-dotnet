// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Coverages.Exceptions;

/// <summary>Structured error metadata attached to <see cref="HonuaCoveragesException"/>.</summary>
public sealed record HonuaCoveragesErrorDetails
{
    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; init; }

    /// <summary>RFC 7807 problem type URI, if present.</summary>
    public string? ProblemType { get; init; }

    /// <summary>RFC 7807 problem title, if present.</summary>
    public string? ProblemTitle { get; init; }

    /// <summary>RFC 7807 problem detail, if present.</summary>
    public string? ProblemDetail { get; init; }

    /// <summary>Inner exception that caused the failure, if any.</summary>
    public Exception? InnerException { get; init; }

    internal HonuaFailureReceipt? FailureReceipt { get; init; }
}

/// <summary>Exception thrown when an OGC API Coverages request fails.</summary>
public sealed class HonuaCoveragesException : HonuaException
{
    /// <summary>Initializes a new instance of <see cref="HonuaCoveragesException"/>.</summary>
    public HonuaCoveragesException()
        : this(HttpStatusCode.InternalServerError, "OGC API Coverages request failed.")
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaCoveragesException"/> with a message.</summary>
    public HonuaCoveragesException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaCoveragesException"/> with a message and inner exception.</summary>
    public HonuaCoveragesException(string message, Exception innerException)
        : this(HttpStatusCode.InternalServerError, message, new HonuaCoveragesErrorDetails { InnerException = innerException })
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaCoveragesException"/> with HTTP status and optional details.</summary>
    public HonuaCoveragesException(
        HttpStatusCode statusCode,
        string message,
        HonuaCoveragesErrorDetails? details = null)
        : base(message, details?.InnerException)
    {
        StatusCode = statusCode;
        ResponseBody = details?.ResponseBody;
        ProblemType = details?.ProblemType;
        ProblemTitle = details?.ProblemTitle;
        ProblemDetail = details?.ProblemDetail;
        FailureReceipt = details?.FailureReceipt
            ?? HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, details?.ResponseBody);
    }

    /// <summary>HTTP status code returned by the server.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code for this failure.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>Normalized machine failure receipt captured from the HTTP response.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; }

    /// <summary>RFC 7807 problem details synthesized from this failure.</summary>
    public override HonuaProblemDetails? ProblemDetails =>
        new HonuaProblemDetails
        {
            Type = ProblemType,
            Title = ProblemTitle,
            Status = (int)StatusCode,
            Detail = ProblemDetail ?? Message,
        };

    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; }

    /// <summary>RFC 7807 problem type URI, if present.</summary>
    public string? ProblemType { get; }

    /// <summary>RFC 7807 problem title, if present.</summary>
    public string? ProblemTitle { get; }

    /// <summary>RFC 7807 problem detail, if present.</summary>
    public string? ProblemDetail { get; }
}
