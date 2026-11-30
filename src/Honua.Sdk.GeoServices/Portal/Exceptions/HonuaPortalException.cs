// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.GeoServices.Portal.Exceptions;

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
        : this(HttpStatusCode.InternalServerError, message, null, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class.</summary>
    public HonuaPortalException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody = null,
        int? portalErrorCode = null,
        IReadOnlyList<string>? details = null)
        : this(statusCode, message, responseBody, portalErrorCode, details, null)
    {
    }

    internal HonuaPortalException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody,
        int? portalErrorCode,
        IReadOnlyList<string>? details,
        Honua.Sdk.Abstractions.HonuaFailureReceipt? failureReceipt)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        PortalErrorCode = portalErrorCode;
        Details = details;
        FailureReceipt = failureReceipt;
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaPortalException"/> class with an inner exception.</summary>
    public HonuaPortalException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody,
        Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
    }

    /// <summary>HTTP status code returned by the server, or the protocol error code mapped to an HTTP status.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <inheritdoc />
    public override int? HttpStatus => (int)StatusCode;

    /// <inheritdoc />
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

    /// <inheritdoc />
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt { get; }

    /// <summary>Server <c>Retry-After</c> delay when the response carried one, or <see langword="null"/> otherwise.</summary>
    public new TimeSpan? RetryAfter { get; init; }
}
