// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.ConsoleShare.Exceptions;

/// <summary>
/// Exception thrown when the Honua Console Share API returns an error HTTP status code.
/// </summary>
public sealed class HonuaConsoleShareApiException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaConsoleShareApiException"/> class.
    /// </summary>
    public HonuaConsoleShareApiException()
        : this(HttpStatusCode.InternalServerError, "Console Share API request failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaConsoleShareApiException"/> class.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    public HonuaConsoleShareApiException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    private Honua.Sdk.Abstractions.HonuaFailureReceipt _failureReceipt;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaConsoleShareApiException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public HonuaConsoleShareApiException(string message, Exception innerException)
        : base(message, innerException)
    {
        StatusCode = HttpStatusCode.InternalServerError;
        _failureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)StatusCode);
    }

    /// <summary>
    /// HTTP status code returned by the server.
    /// </summary>
    public HttpStatusCode StatusCode { get; }

    /// <inheritdoc />
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>Normalized machine failure receipt captured from the Console Share API response.</summary>
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    /// <inheritdoc />
    public override Honua.Sdk.Abstractions.HonuaProblemDetails? ProblemDetails =>
        ProblemTitle is null && ProblemDetail is null
            ? null
            : new Honua.Sdk.Abstractions.HonuaProblemDetails
            {
                Status = (int)StatusCode,
                Title = ProblemTitle,
                Detail = ProblemDetail,
            };

    /// <summary>
    /// Problem detail title, when the server returned a problem-details document.
    /// </summary>
    public string? ProblemTitle { get; }

    /// <summary>
    /// Problem detail body, when the server returned a problem-details document.
    /// </summary>
    public string? ProblemDetail { get; }

    /// <summary>
    /// The raw response body, if available.
    /// </summary>
    public string? ResponseBody { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaConsoleShareApiException"/> class.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by the server.</param>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="responseBody">The raw response body, if available.</param>
    /// <param name="problemTitle">Problem title supplied by the server, if any.</param>
    /// <param name="problemDetail">Problem detail supplied by the server, if any.</param>
    public HonuaConsoleShareApiException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody = null,
        string? problemTitle = null,
        string? problemDetail = null)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        ProblemTitle = problemTitle;
        ProblemDetail = problemDetail;
        _failureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }

    internal HonuaConsoleShareApiException WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceipt receipt)
    {
        _failureReceipt = receipt;
        return this;
    }
}
