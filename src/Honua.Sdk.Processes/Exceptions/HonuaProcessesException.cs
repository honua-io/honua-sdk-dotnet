// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Processes.Exceptions;

/// <summary>
/// Exception thrown when an OGC API Processes request fails.
/// </summary>
public sealed class HonuaProcessesException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaProcessesException"/> class.
    /// </summary>
    public HonuaProcessesException()
        : this(HttpStatusCode.InternalServerError, "OGC API Processes request failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaProcessesException"/> class.
    /// </summary>
    public HonuaProcessesException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaProcessesException"/> class with an inner exception.
    /// </summary>
    public HonuaProcessesException(string message, Exception innerException)
        : this(HttpStatusCode.InternalServerError, message, null, innerException)
    {
    }

    /// <summary>
    /// HTTP status code returned by the server.
    /// </summary>
    public HttpStatusCode StatusCode { get; }

    /// <inheritdoc />
    public override int? HttpStatus => (int)StatusCode;

    /// <inheritdoc />
    public override Honua.Sdk.Abstractions.HonuaProblemDetails? ProblemDetails =>
        ProblemType is null && ProblemTitle is null && ProblemDetail is null
            ? null
            : new Honua.Sdk.Abstractions.HonuaProblemDetails
            {
                Type = ProblemType,
                Title = ProblemTitle,
                Status = (int)StatusCode,
                Detail = ProblemDetail,
            };

    /// <summary>
    /// Problem type URI, if supplied by the server.
    /// </summary>
    public string? ProblemType { get; }

    /// <summary>
    /// Problem title, if supplied by the server.
    /// </summary>
    public string? ProblemTitle { get; }

    /// <summary>
    /// Problem detail, if supplied by the server.
    /// </summary>
    public string? ProblemDetail { get; }

    /// <summary>
    /// Raw response body.
    /// </summary>
    public string? ResponseBody { get; }

    /// <summary>
    /// Job identifier, when a bounded execution or wait has observed a job before failing.
    /// </summary>
    public string? JobId { get; internal set; }

    private Honua.Sdk.Abstractions.HonuaFailureReceipt _failureReceipt;

    /// <summary>Normalized machine failure receipt captured from the HTTP response.</summary>
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaProcessesException"/> class.
    /// </summary>
    public HonuaProcessesException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody = null,
        string? problemType = null,
        string? problemTitle = null,
        string? problemDetail = null)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        ProblemType = problemType;
        ProblemTitle = problemTitle;
        ProblemDetail = problemDetail;
        _failureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaProcessesException"/> class with an inner exception.
    /// </summary>
    public HonuaProcessesException(HttpStatusCode statusCode, string message, string? responseBody, Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        _failureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }

    internal HonuaProcessesException WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceipt receipt)
    {
        _failureReceipt = receipt;
        return this;
    }
}
