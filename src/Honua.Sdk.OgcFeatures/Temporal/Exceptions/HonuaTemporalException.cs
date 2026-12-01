// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Temporal.Exceptions;

/// <summary>Exception thrown when a Honua temporal history API request fails.</summary>
public sealed class HonuaTemporalException : HonuaException
{
    private HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new instance of the <see cref="HonuaTemporalException"/> class.</summary>
    public HonuaTemporalException()
        : this(HttpStatusCode.InternalServerError, "Honua temporal history request failed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaTemporalException"/> class with a message.</summary>
    public HonuaTemporalException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaTemporalException"/> class with a message and inner exception.</summary>
    public HonuaTemporalException(string message, Exception innerException)
        : base(message, innerException)
    {
        StatusCode = HttpStatusCode.InternalServerError;
        _failureReceipt = HonuaFailureReceiptFactory.FromHttpStatus((int)StatusCode, null);
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaTemporalException"/> class with an HTTP status code and message.</summary>
    public HonuaTemporalException(HttpStatusCode statusCode, string message, string? responseBody = null)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        _failureReceipt = HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }

    /// <summary>HTTP status code returned by the server.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>HTTP status code as an integer for shared exception handling.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>Parsed RFC 7807 problem details from the response, when available.</summary>
    public override HonuaProblemDetails? ProblemDetails =>
        HonuaProblemDetails.WithType(
            HonuaProblemDetails.CreateIfPresent((int)StatusCode, ProblemTitle, ProblemDetail),
            (int)StatusCode,
            ProblemType);

    /// <summary>RFC 7807 problem type URI, when available.</summary>
    public string? ProblemType { get; init; }

    /// <summary>RFC 7807 problem title, when available.</summary>
    public string? ProblemTitle { get; init; }

    /// <summary>RFC 7807 problem detail, when available.</summary>
    public string? ProblemDetail { get; init; }

    /// <summary>Raw response body, when available.</summary>
    public string? ResponseBody { get; }

    /// <summary>Normalized machine failure receipt captured from the HTTP response.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    internal HonuaTemporalException WithFailureReceipt(HonuaFailureReceipt receipt)
    {
        _failureReceipt = receipt;
        return this;
    }
}
