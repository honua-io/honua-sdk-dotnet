// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Coverages.Exceptions;

/// <summary>Structured payload metadata attached to <see cref="HonuaRasterBudgetException"/>.</summary>
public sealed record HonuaRasterBudgetDetails
{
    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; init; }

    /// <summary>RFC 7807 problem type URI, if present.</summary>
    public string? ProblemType { get; init; }

    /// <summary>RFC 7807 problem title, if present.</summary>
    public string? ProblemTitle { get; init; }

    /// <summary>RFC 7807 problem detail, if present.</summary>
    public string? ProblemDetail { get; init; }

    /// <summary>Parsed JSON payload preserving server budget diagnostics or promotion metadata.</summary>
    public JsonElement? Payload { get; init; }

    /// <summary>Inner exception that caused the failure, if any.</summary>
    public Exception? InnerException { get; init; }
}

/// <summary>Exception thrown when a raster coverage request exceeds the server synchronous output budget (HTTP 413).</summary>
public class HonuaRasterBudgetException : HonuaException
{
    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/>.</summary>
    public HonuaRasterBudgetException()
        : this(HttpStatusCode.RequestEntityTooLarge, "Raster coverage request exceeded the synchronous response budget.")
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/> with a message.</summary>
    public HonuaRasterBudgetException(string message)
        : this(HttpStatusCode.RequestEntityTooLarge, message)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/> with a message and inner exception.</summary>
    public HonuaRasterBudgetException(string message, Exception innerException)
        : this(HttpStatusCode.RequestEntityTooLarge, message, new HonuaRasterBudgetDetails { InnerException = innerException })
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/> with HTTP status and optional budget details.</summary>
    public HonuaRasterBudgetException(
        HttpStatusCode statusCode,
        string message,
        HonuaRasterBudgetDetails? details = null)
        : base(message, details?.InnerException)
    {
        StatusCode = statusCode;
        ResponseBody = details?.ResponseBody;
        ProblemType = details?.ProblemType;
        ProblemTitle = details?.ProblemTitle;
        ProblemDetail = details?.ProblemDetail;
        Details = details?.Payload;
    }

    /// <summary>HTTP status code returned by the server (normally 413).</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code for this failure.</summary>
    public override int? HttpStatus => (int)StatusCode;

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

    /// <summary>Parsed JSON payload returned with the 413 response, when available.</summary>
    public JsonElement? Details { get; }
}
