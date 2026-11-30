// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.GeoServices.Portal.Exceptions;

/// <summary>Structured error metadata attached to a <see cref="HonuaPortalException"/>.</summary>
public sealed record HonuaPortalErrorDetails
{
    /// <summary>Protocol-specific error code returned in the Portal error envelope, if available.</summary>
    public int? PortalErrorCode { get; init; }

    /// <summary>Additional error detail strings from the Portal error envelope, if available.</summary>
    public IReadOnlyList<string>? Details { get; init; }

    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; init; }

    /// <summary>Server <c>Retry-After</c> delay when the response carried one, or <see langword="null"/> otherwise.</summary>
    public TimeSpan? RetryAfter { get; init; }

    internal Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt { get; init; }
}

/// <summary>Exception thrown when a Honua Portal facade request fails, including HTTP 200 protocol error envelopes.</summary>
public sealed class HonuaPortalException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class.</summary>
    public HonuaPortalException()
        : this(HttpStatusCode.InternalServerError, "Portal request failed.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class.</summary>
    public HonuaPortalException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class with an inner exception.</summary>
    public HonuaPortalException(string message, Exception innerException)
        : this(HttpStatusCode.InternalServerError, message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class with an HTTP status and optional metadata.</summary>
    public HonuaPortalException(
        HttpStatusCode statusCode,
        string message,
        HonuaPortalErrorDetails? errorDetails = null)
        : base(message)
    {
        StatusCode = statusCode;
        PortalErrorCode = errorDetails?.PortalErrorCode;
        Details = errorDetails?.Details;
        ResponseBody = errorDetails?.ResponseBody;
        FailureReceipt = errorDetails?.FailureReceipt
            ?? Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus(
                (int)statusCode,
                errorDetails?.ResponseBody,
                errorDetails?.PortalErrorCode?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        RetryAfter = errorDetails?.RetryAfter;
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class with an HTTP status and inner exception.</summary>
    public HonuaPortalException(
        HttpStatusCode statusCode,
        string message,
        Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        FailureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode);
    }

    /// <summary>HTTP status code returned by the server, or the protocol error code mapped to an HTTP status.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Numeric HTTP status code associated with this failure.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>Problem-details summary describing this failure.</summary>
    public override Honua.Sdk.Abstractions.HonuaProblemDetails? ProblemDetails =>
        new Honua.Sdk.Abstractions.HonuaProblemDetails
        {
            Status = (int)StatusCode,
            Detail = Message,
        };

    /// <summary>Protocol-specific error code returned in the Portal error envelope, if available.</summary>
    public int? PortalErrorCode { get; }

    /// <summary>Additional error detail strings from the Portal error envelope, if available.</summary>
    public IReadOnlyList<string>? Details { get; }

    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; }

    /// <summary>Structured failure receipt captured from the HTTP response, if available.</summary>
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt { get; }

    /// <summary>Server <c>Retry-After</c> delay when the response carried one, or <see langword="null"/> otherwise.</summary>
    public new TimeSpan? RetryAfter { get; init; }
}
