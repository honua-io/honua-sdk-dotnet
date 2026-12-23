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
public class HonuaRasterBudgetException : HonuaHttpException
{
    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/>.</summary>
    public HonuaRasterBudgetException()
        : base("Raster coverage request exceeded the synchronous response budget.")
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/> with a message.</summary>
    public HonuaRasterBudgetException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/> with a message and inner exception.</summary>
    public HonuaRasterBudgetException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of <see cref="HonuaRasterBudgetException"/> with HTTP status and optional budget details.</summary>
    public HonuaRasterBudgetException(
        HttpStatusCode statusCode,
        string message,
        HonuaRasterBudgetDetails? details = null)
        : this(message, statusCode, HonuaRasterBudgetParser.ResolveBudgetDetails(statusCode, details))
    {
    }

    private HonuaRasterBudgetException(string message, HttpStatusCode statusCode, HonuaRasterBudgetDetails resolved)
        : base(message, CreateFailure(statusCode, resolved))
    {
        Details = resolved.Payload;
        Dimension = resolved.Dimension;
        Requested = resolved.Requested;
        Limit = resolved.Limit;
        Surface = resolved.Surface;
        Operation = resolved.Operation;
        Code = resolved.Code;
        ExceptionCode = resolved.ExceptionCode;
        Promotion = resolved.Promotion;
    }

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

    private static HonuaHttpFailure CreateFailure(HttpStatusCode statusCode, HonuaRasterBudgetDetails resolved)
    {
        HonuaFailureReceipt receipt = resolved.FailureReceipt ?? BuildFallbackReceipt(statusCode, resolved);
        return new HonuaHttpFailure
        {
            StatusCode = statusCode,
            ResponseBody = resolved.ResponseBody,
            Receipt = receipt with { RetryAfter = receipt.RetryAfter ?? resolved.RetryAfter },
            InnerException = resolved.InnerException,
        };
    }

    private static HonuaFailureReceipt BuildFallbackReceipt(
        HttpStatusCode statusCode,
        HonuaRasterBudgetDetails resolved) =>
        resolved.ExceptionCode is not null
            ? HonuaFailureReceiptFactory.FromOwsStatus((int)statusCode, resolved.ResponseBody, resolved.ExceptionCode)
            : HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, resolved.ResponseBody, resolved.Code);
}
