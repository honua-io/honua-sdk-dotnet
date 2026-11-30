// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Coverages.Exceptions;

namespace Honua.Sdk.Cog.Exceptions;

/// <summary>Structured context attached to <see cref="HonuaCogException"/>.</summary>
public sealed record HonuaCogErrorDetails
{
    /// <summary>HTTP status code returned by the server, when available.</summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>Raw response body, when available.</summary>
    public string? ResponseBody { get; init; }

    /// <summary>RFC 7807 problem type URI, when present.</summary>
    public string? ProblemType { get; init; }

    /// <summary>RFC 7807 problem title, when present.</summary>
    public string? ProblemTitle { get; init; }

    /// <summary>RFC 7807 problem detail, when present.</summary>
    public string? ProblemDetail { get; init; }

    /// <summary>Normalized failure receipt captured from the terminal HTTP boundary.</summary>
    public HonuaFailureReceipt? FailureReceipt { get; init; }

    /// <summary>Underlying exception, if any.</summary>
    public Exception? InnerException { get; init; }
}

/// <summary>Base exception thrown by <see cref="HonuaCogClient"/> and <see cref="HonuaCogSession"/>.</summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "COG failures require a stable machine error code and message.")]
public class HonuaCogException : HonuaException
{
    private readonly HonuaFailureReceipt? _failureReceipt;

    /// <summary>Initializes a new <see cref="HonuaCogException"/> with a machine code, message, and optional details.</summary>
    public HonuaCogException(string errorCode, string message, HonuaCogErrorDetails? details = null)
        : base(message, details?.InnerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ErrorCode = errorCode;
        StatusCode = details?.StatusCode;
        ResponseBody = details?.ResponseBody;
        ProblemType = details?.ProblemType;
        ProblemTitle = details?.ProblemTitle;
        ProblemDetail = details?.ProblemDetail;
        _failureReceipt = details?.FailureReceipt ?? BuildLocalReceipt(errorCode, details?.StatusCode);
    }

    /// <summary>Stable machine-readable COG error code.</summary>
    public string ErrorCode { get; }

    /// <summary>HTTP status code returned by the server, when available.</summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>Normalized HTTP status code for this failure.</summary>
    public override int? HttpStatus => StatusCode is { } status ? (int)status : null;

    /// <summary>Raw response body, when available.</summary>
    public string? ResponseBody { get; }

    /// <summary>RFC 7807 problem type URI, when present.</summary>
    public string? ProblemType { get; }

    /// <summary>RFC 7807 problem title, when present.</summary>
    public string? ProblemTitle { get; }

    /// <summary>RFC 7807 problem detail, when present.</summary>
    public string? ProblemDetail { get; }

    /// <summary>Normalized machine failure receipt.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    /// <summary>RFC 7807 problem details synthesized from this failure.</summary>
    public override HonuaProblemDetails? ProblemDetails =>
        StatusCode is { } status
            ? new HonuaProblemDetails
            {
                Type = ProblemType,
                Title = ProblemTitle,
                Status = (int)status,
                Detail = ProblemDetail ?? Message,
            }
            : null;

    private static HonuaFailureReceipt BuildLocalReceipt(string errorCode, HttpStatusCode? statusCode) => new()
    {
        TransportStatus = statusCode is { } s ? (int)s : null,
        Kind = statusCode switch
        {
            HttpStatusCode.Unauthorized => HonuaFailureKind.Authentication,
            HttpStatusCode.Forbidden => HonuaFailureKind.Authorization,
            HttpStatusCode.NotFound => HonuaFailureKind.NotFound,
            HttpStatusCode.TooManyRequests => HonuaFailureKind.Throttled,
            HttpStatusCode.ServiceUnavailable => HonuaFailureKind.Unavailable,
            _ => HonuaFailureKind.Validation,
        },
        Code = errorCode,
        Retryable = statusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable,
    };
}

/// <summary>Exception thrown when Honua Server returns HTTP 501 because a COG requires asynchronous promotion.</summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "Unsupported capability failures carry a classified disposition and optional promotion hint.")]
public sealed class HonuaCogUnsupportedCapabilityException : HonuaCogException
{
    /// <summary>Initializes a new <see cref="HonuaCogUnsupportedCapabilityException"/>.</summary>
    public HonuaCogUnsupportedCapabilityException(
        string errorCode,
        string message,
        HonuaCogUnsupportedDetails details)
        : base(errorCode, message, (details ?? throw new ArgumentNullException(nameof(details))).ErrorDetails)
    {
        Disposition = details.Disposition;
        Promotion = details.Promotion;
    }

    /// <summary>Support-matrix disposition describing why direct serving was declined.</summary>
    public CogSupportDisposition Disposition { get; }

    /// <summary>Structured asynchronous promotion guidance, when supplied by the server.</summary>
    public CogPromotionHint? Promotion { get; }
}

/// <summary>Additional metadata for <see cref="HonuaCogUnsupportedCapabilityException"/>.</summary>
public sealed record HonuaCogUnsupportedDetails
{
    /// <summary>Support-matrix disposition describing why direct serving was declined.</summary>
    public required CogSupportDisposition Disposition { get; init; }

    /// <summary>Structured asynchronous promotion guidance, when supplied by the server.</summary>
    public CogPromotionHint? Promotion { get; init; }

    /// <summary>Base HTTP and RFC 7807 error details.</summary>
    public HonuaCogErrorDetails? ErrorDetails { get; init; }
}

/// <summary>Typed budget and promotion diagnostics attached to <see cref="HonuaCogBudgetException"/>.</summary>
public sealed record HonuaCogBudgetDiagnostics
{
    /// <summary>Base raster budget details shared with <see cref="HonuaRasterBudgetException"/>.</summary>
    public HonuaRasterBudgetDetails? BaseDetails { get; init; }

    /// <summary>Stable server error code (for example <c>RASTER_BUDGET_EXCEEDED</c> or <c>RASTER_CONCURRENCY_EXCEEDED</c>).</summary>
    public string? Code { get; init; }

    /// <summary>Server raster surface name (for example <c>cog</c>).</summary>
    public string? Surface { get; init; }

    /// <summary>Server operation name.</summary>
    public string? Operation { get; init; }

    /// <summary>Budget dimension exceeded, when reported.</summary>
    public string? Dimension { get; init; }

    /// <summary>Requested work units along <see cref="Dimension"/>, when reported.</summary>
    public long? Requested { get; init; }

    /// <summary>Configured server limit along <see cref="Dimension"/>, when reported.</summary>
    public long? Limit { get; init; }

    /// <summary>Retry delay in seconds for HTTP 429 concurrency limits, when supplied.</summary>
    public int? RetryAfterSeconds { get; init; }

    /// <summary>Structured OGC Processes promotion hint (typically <c>raster.resample</c>), when supplied.</summary>
    public CogPromotionHint? Promotion { get; init; }

    /// <summary>Normalized failure receipt captured from the server response.</summary>
    public HonuaFailureReceipt? FailureReceipt { get; init; }
}

/// <summary>Exception thrown when a COG tile request exceeds synchronous server raster budgets (HTTP 413) or concurrency limits (HTTP 429).</summary>
[SuppressMessage(
    "Design",
    "CA1032:Implement standard exception constructors",
    Justification = "COG budget failures carry structured server budget diagnostics and promotion hints.")]
public sealed class HonuaCogBudgetException : HonuaRasterBudgetException
{
    /// <summary>Initializes a new <see cref="HonuaCogBudgetException"/> with HTTP status, message, and typed diagnostics.</summary>
    public HonuaCogBudgetException(
        HttpStatusCode statusCode,
        string message,
        HonuaCogBudgetDiagnostics? diagnostics = null)
        : base(statusCode, message, diagnostics?.BaseDetails)
    {
        Code = diagnostics?.Code
            ?? (statusCode == HttpStatusCode.TooManyRequests ? "RASTER_CONCURRENCY_EXCEEDED" : "RASTER_BUDGET_EXCEEDED");
        Surface = diagnostics?.Surface;
        Operation = diagnostics?.Operation;
        Dimension = diagnostics?.Dimension;
        Requested = diagnostics?.Requested;
        Limit = diagnostics?.Limit;
        RetryAfterSeconds = diagnostics?.RetryAfterSeconds;
        Promotion = diagnostics?.Promotion;
        var baseReceipt = diagnostics?.FailureReceipt ?? new HonuaFailureReceipt
        {
            TransportStatus = (int)statusCode,
            Kind = statusCode == HttpStatusCode.TooManyRequests ? HonuaFailureKind.Throttled : HonuaFailureKind.Validation,
            Code = Code,
            Retryable = statusCode == HttpStatusCode.TooManyRequests,
            RetryAfter = RetryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
        };
        FailureReceipt = ApplyRetryAfter(baseReceipt, RetryAfterSeconds);
    }

    private static HonuaFailureReceipt ApplyRetryAfter(HonuaFailureReceipt receipt, int? retryAfterSeconds)
    {
        if (receipt.RetryAfter is not null || retryAfterSeconds is not { } seconds)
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
            RetryAfter = TimeSpan.FromSeconds(seconds),
            CorrelationId = receipt.CorrelationId,
            FieldErrors = receipt.FieldErrors,
            ProtocolMetadata = receipt.ProtocolMetadata,
        };
    }

    /// <summary>Stable server budget or concurrency machine code.</summary>
    public string Code { get; }

    /// <summary>Server raster surface name.</summary>
    public string? Surface { get; }

    /// <summary>Server operation name.</summary>
    public string? Operation { get; }

    /// <summary>Budget dimension exceeded, when reported.</summary>
    public string? Dimension { get; }

    /// <summary>Requested work units along <see cref="Dimension"/>, when reported.</summary>
    public long? Requested { get; }

    /// <summary>Configured server limit along <see cref="Dimension"/>, when reported.</summary>
    public long? Limit { get; }

    /// <summary>Retry delay in seconds when rate-limited (HTTP 429).</summary>
    public int? RetryAfterSeconds { get; }

    /// <summary>Structured asynchronous promotion hint (such as <c>raster.resample</c>), when supplied.</summary>
    public CogPromotionHint? Promotion { get; }

    /// <summary>Normalized machine failure receipt for this budget or concurrency rejection.</summary>
    public override HonuaFailureReceipt? FailureReceipt { get; }
}
