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
public class HonuaCogException : HonuaHttpException
{
    /// <summary>Initializes a new <see cref="HonuaCogException"/> with a machine code, message, and optional details.</summary>
    public HonuaCogException(string errorCode, string message, HonuaCogErrorDetails? details = null)
        : base(message, CreateFailure(errorCode, details))
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ErrorCode = errorCode;
    }

    /// <summary>Stable machine-readable COG error code.</summary>
    public string ErrorCode { get; }

    private static HonuaHttpFailure CreateFailure(string errorCode, HonuaCogErrorDetails? details) => new()
    {
        StatusCode = details?.StatusCode,
        ResponseBody = details?.ResponseBody,
        Receipt = details?.FailureReceipt ?? CreateLocalReceipt(errorCode, details?.StatusCode),
        InnerException = details?.InnerException,
    };

    private static HonuaFailureReceipt CreateLocalReceipt(string errorCode, HttpStatusCode? statusCode) =>
        statusCode is { } status && (int)status >= 400
            ? HonuaFailureReceiptFactory.FromHttpStatus((int)status) with { Code = errorCode }
            : HonuaFailureReceiptFactory.FromClientFailure(ClassifyLocal(errorCode), errorCode) with
            {
                TransportStatus = (int?)statusCode,
            };

    private static HonuaFailureKind ClassifyLocal(string errorCode) => errorCode switch
    {
        "invalid-metadata" or "invalid-range-response" or "whole-file-disallowed" or "redirect-disallowed"
            or "asset-changed" or "unsupported-format"
            or "ZARR_DATA_INVALID" or "ZARR_CODEC_UNSUPPORTED" or "ZARR_METADATA_TOO_LARGE" or "ZARR_CHUNK_TOO_LARGE"
            or "PMTILES_ARCHIVE_INVALID" or "PMTILES_RANGE_TOO_LARGE" => HonuaFailureKind.InvalidResponse,
        "ZARR_METADATA_NOT_FOUND" => HonuaFailureKind.NotFound,
        _ => HonuaFailureKind.Validation,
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
        : base(statusCode, message, BuildBaseDetails(statusCode, diagnostics))
    {
        RetryAfterSeconds = diagnostics?.RetryAfterSeconds;
    }

    /// <summary>Retry delay in seconds when rate-limited (HTTP 429).</summary>
    public int? RetryAfterSeconds { get; }

    private static HonuaRasterBudgetDetails BuildBaseDetails(
        HttpStatusCode statusCode,
        HonuaCogBudgetDiagnostics? diagnostics)
    {
        var baseDetails = diagnostics?.BaseDetails ?? new HonuaRasterBudgetDetails();
        var promotion = diagnostics?.Promotion is { } p
            ? new HonuaRasterPromotionHint
            {
                ProcessId = p.ProcessId,
                SubmitUrl = p.SubmitUrl,
                Guidance = p.Guidance,
            }
            : baseDetails.Promotion;
        var code = diagnostics?.Code
            ?? baseDetails.Code
            ?? (statusCode == HttpStatusCode.TooManyRequests ? "RASTER_CONCURRENCY_EXCEEDED" : "RASTER_BUDGET_EXCEEDED");
        return baseDetails with
        {
            Code = code,
            Surface = diagnostics?.Surface ?? baseDetails.Surface,
            Operation = diagnostics?.Operation ?? baseDetails.Operation,
            Dimension = diagnostics?.Dimension ?? baseDetails.Dimension,
            Requested = diagnostics?.Requested ?? baseDetails.Requested,
            Limit = diagnostics?.Limit ?? baseDetails.Limit,
            RetryAfter = diagnostics?.RetryAfterSeconds is { } sec ? TimeSpan.FromSeconds(sec) : baseDetails.RetryAfter,
            Promotion = promotion,
            FailureReceipt = diagnostics?.FailureReceipt ?? baseDetails.FailureReceipt,
        };
    }
}
