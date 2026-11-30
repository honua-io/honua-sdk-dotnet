// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin.Exceptions;

/// <summary>
/// Exception thrown when the Honua Admin API returns an error HTTP status code.
/// </summary>
public sealed class HonuaAdminApiException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminApiException"/> class.
    /// </summary>
    public HonuaAdminApiException()
        : this(HttpStatusCode.InternalServerError, "Admin API request failed.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminApiException"/> class.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    public HonuaAdminApiException(string message)
        : this(HttpStatusCode.InternalServerError, message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminApiException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public HonuaAdminApiException(string message, Exception innerException)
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
    public override Honua.Sdk.Abstractions.HonuaProblemDetails? ProblemDetails
    {
        get
        {
            // Surface the full RFC 7807 document (type/title/detail/instance) when the body carries
            // one, rather than collapsing it to a single message.
            if (Honua.Sdk.Abstractions.HonuaProblemDetailsParser.TryParse(ResponseBody, out var problem) && problem is not null)
            {
                return problem with { Status = problem.Status ?? (int)StatusCode };
            }

            return new Honua.Sdk.Abstractions.HonuaProblemDetails
            {
                Status = (int)StatusCode,
                Detail = Message,
            };
        }
    }

    /// <summary>
    /// The raw response body, if available.
    /// </summary>
    public string? ResponseBody { get; }

    /// <summary>
    /// Pre-apply construct accounting from a migration-batch HTTP 422 refusal, when the response carried it.
    /// Null for every other admin error.
    /// </summary>
    public MigrationConstructAccountingReport? ConstructAccounting { get; }

    /// <inheritdoc />
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminApiException"/> class.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by the server.</param>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="responseBody">The raw response body, if available.</param>
    public HonuaAdminApiException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody = null)
        : this(statusCode, message, responseBody, (Honua.Sdk.Abstractions.HonuaFailureReceipt?)null)
    {
    }

    internal HonuaAdminApiException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody,
        Honua.Sdk.Abstractions.HonuaFailureReceipt? failureReceipt,
        MigrationConstructAccountingReport? constructAccounting = null)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        FailureReceipt = failureReceipt
            ?? Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
        ConstructAccounting = constructAccounting;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminApiException"/> class with an inner exception.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by the server.</param>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="responseBody">The raw response body, if available.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public HonuaAdminApiException(HttpStatusCode statusCode, string message, string? responseBody, Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        FailureReceipt = Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }
}
