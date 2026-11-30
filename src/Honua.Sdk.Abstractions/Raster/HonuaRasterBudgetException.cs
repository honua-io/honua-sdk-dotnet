// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Raster;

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

    /// <summary>Budget dimension that was exceeded, such as outputCells or decodedBytes.</summary>
    public string? Dimension { get; init; }

    /// <summary>Requested quantity along <see cref="Dimension"/>, when reported by the server.</summary>
    public long? Requested { get; init; }

    /// <summary>Configured synchronous limit along <see cref="Dimension"/>, when reported by the server.</summary>
    public long? Limit { get; init; }

    /// <summary>Server-declared retry delay for concurrency-limited responses, when available.</summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>Raster protocol surface reported by the server, such as ogc-coverages or wcs.</summary>
    public string? Surface { get; init; }

    /// <summary>Server operation name associated with the rejected request, if reported.</summary>
    public string? Operation { get; init; }

    /// <summary>Machine-readable server error code, such as RASTER_BUDGET_EXCEEDED.</summary>
    public string? Code { get; init; }

    /// <summary>OGC ExceptionReport code when the rejection arrived as WCS OWS XML.</summary>
    public string? ExceptionCode { get; init; }

    /// <summary>Structured async geoprocessing promotion target suggested by the server.</summary>
    public HonuaRasterPromotionHint? Promotion { get; init; }

    /// <summary>Inner exception that caused the failure, if any.</summary>
    public Exception? InnerException { get; init; }

    internal HonuaFailureReceipt? FailureReceipt { get; init; }
}

/// <summary>Exception thrown when a raster coverage request exceeds synchronous output budgets (HTTP 413) or concurrency limits (HTTP 429).</summary>
public class HonuaRasterBudgetException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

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
        HonuaRasterBudgetDetails resolved = HonuaRasterBudgetParser.ResolveBudgetDetails(statusCode, details);
        StatusCode = statusCode;
        ResponseBody = resolved.ResponseBody;
        ProblemType = resolved.ProblemType;
        ProblemTitle = resolved.ProblemTitle;
        ProblemDetail = resolved.ProblemDetail;
        Details = resolved.Payload;
        Dimension = resolved.Dimension;
        Requested = resolved.Requested;
        Limit = resolved.Limit;
        Surface = resolved.Surface;
        Operation = resolved.Operation;
        Code = resolved.Code;
        ExceptionCode = resolved.ExceptionCode;
        Promotion = resolved.Promotion;
        _failureReceipt = ApplyRetryAfter(
            resolved.FailureReceipt ?? BuildFallbackReceipt(statusCode, resolved),
            resolved.RetryAfter);
    }

    /// <summary>HTTP status code returned by the server (normally 413 or 429).</summary>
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

    /// <summary>Normalized machine failure receipt captured from the budget rejection response.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    /// <summary>Raw response body, if available.</summary>
    public string? ResponseBody { get; }

    /// <summary>RFC 7807 problem type URI, if present.</summary>
    public string? ProblemType { get; }

    /// <summary>RFC 7807 problem title, if present.</summary>
    public string? ProblemTitle { get; }

    /// <summary>RFC 7807 problem detail, if present.</summary>
    public string? ProblemDetail { get; }

    /// <summary>Parsed JSON payload returned with the rejection response, when available.</summary>
    public JsonElement? Details { get; }

    /// <summary>Budget dimension that was exceeded, such as outputCells or decodedBytes.</summary>
    public string? Dimension { get; }

    /// <summary>Requested quantity along <see cref="Dimension"/>, when reported by the server.</summary>
    public long? Requested { get; }

    /// <summary>Configured synchronous limit along <see cref="Dimension"/>, when reported by the server.</summary>
    public long? Limit { get; }

    /// <summary>Raster protocol surface reported by the server, such as ogc-coverages or wcs.</summary>
    public string? Surface { get; }

    /// <summary>Server operation name associated with the rejected request, if reported.</summary>
    public string? Operation { get; }

    /// <summary>Machine-readable server error code, such as RASTER_BUDGET_EXCEEDED.</summary>
    public string? Code { get; }

    /// <summary>OGC ExceptionReport code when the rejection arrived as WCS OWS XML.</summary>
    public string? ExceptionCode { get; }

    /// <summary>Structured async geoprocessing promotion target suggested by the server.</summary>
    public HonuaRasterPromotionHint? Promotion { get; }

    private static HonuaFailureReceipt BuildFallbackReceipt(
        HttpStatusCode statusCode,
        HonuaRasterBudgetDetails resolved) =>
        resolved.ExceptionCode is not null
            ? HonuaFailureReceiptFactory.FromOwsStatus((int)statusCode, resolved.ResponseBody, resolved.ExceptionCode)
            : HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, resolved.ResponseBody, resolved.Code);

    private static HonuaFailureReceipt ApplyRetryAfter(
        HonuaFailureReceipt receipt,
        TimeSpan? retryAfter)
    {
        if (retryAfter is null || receipt.RetryAfter is not null)
        {
            return receipt;
        }

        return new HonuaFailureReceipt
        {
            TransportStatus = receipt.TransportStatus,
            ProtocolCode = receipt.ProtocolCode,
            Kind = receipt.Kind,
            Code = receipt.Code,
            Retryable = receipt.Retryable,
            RetryAfter = retryAfter,
            CorrelationId = receipt.CorrelationId,
            FieldErrors = receipt.FieldErrors,
            ProtocolMetadata = receipt.ProtocolMetadata,
        };
    }
}
