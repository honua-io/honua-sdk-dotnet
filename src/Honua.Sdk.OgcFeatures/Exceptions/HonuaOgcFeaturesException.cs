// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.OgcFeatures.Exceptions;

/// <summary>
/// Exception thrown when an OGC API Features request fails, including RFC 7807 Problem Details responses.
/// </summary>
public sealed class HonuaOgcFeaturesException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaOgcFeaturesException"/> class.
    /// </summary>
    public HonuaOgcFeaturesException()
        : this(HttpStatusCode.InternalServerError, "OGC API Features request failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaOgcFeaturesException"/> class.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    public HonuaOgcFeaturesException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaOgcFeaturesException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public HonuaOgcFeaturesException(string message, Exception innerException)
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
    /// The RFC 7807 problem type URI, if available.
    /// </summary>
    public string? ProblemType { get; }

    /// <summary>
    /// The RFC 7807 problem title, if available.
    /// </summary>
    public string? ProblemTitle { get; }

    /// <summary>
    /// The RFC 7807 problem detail, if available.
    /// </summary>
    public string? ProblemDetail { get; }

    /// <summary>
    /// The raw response body, if available.
    /// </summary>
    public string? ResponseBody { get; }

    private Honua.Sdk.Abstractions.HonuaFailureReceipt _failureReceipt;

    /// <summary>Normalized machine failure receipt captured from the HTTP response.</summary>
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaOgcFeaturesException"/> class.
    /// </summary>
    public HonuaOgcFeaturesException(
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
    /// Initializes a new instance of the <see cref="HonuaOgcFeaturesException"/> class with an inner exception.
    /// </summary>
    public HonuaOgcFeaturesException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody,
        Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        _failureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }

    internal HonuaOgcFeaturesException WithFailureReceipt(Honua.Sdk.Abstractions.HonuaFailureReceipt receipt)
    {
        _failureReceipt = receipt;
        return this;
    }
}
