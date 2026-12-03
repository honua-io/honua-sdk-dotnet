// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Raster;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Wcs.Parsing;

namespace Honua.Sdk.Coverages.Internal;

internal static class CoverageErrorHelper
{
    public static bool IsBudgetExceeded(HttpStatusCode statusCode, string? body = null)
    {
        if (HonuaRasterBudgetParser.IsJsonBudgetExceeded(statusCode, body))
        {
            return true;
        }

        return statusCode == HttpStatusCode.TooManyRequests
            && WcsXmlParser.TryParseExceptionReport(body) is not null;
    }

    public static HonuaRasterBudgetException CreateBudgetException(
        HttpResponseMessage response,
        string? body,
        string? fallbackMessage = null)
    {
        string fallback = fallbackMessage
            ?? (string.IsNullOrWhiteSpace(response.ReasonPhrase)
                ? "Raster coverage request exceeded the synchronous response budget."
                : response.ReasonPhrase);

        WcsExceptionReport? owsReport = WcsXmlParser.TryParseExceptionReport(body);
        string message = owsReport is not null
            ? owsReport.ExceptionText ?? $"WCS exception: {owsReport.ExceptionCode}"
            : HonuaProblemDetailsParser.ResolveMessage(body, fallback, out _);
        HonuaProblemDetails? problem = HonuaProblemDetailsParser.TryParse(body, out HonuaProblemDetails? parsed)
            ? parsed
            : null;
        JsonElement? payload = HonuaRasterBudgetParser.TryParseJsonPayload(body);

        HonuaFailureReceipt receipt = owsReport is not null
            ? HonuaFailureReceiptFactory.FromOwsResponse(response, body, owsReport.ExceptionCode)
            : HonuaFailureReceiptFactory.FromHttpResponse(response, body);

        HonuaRasterBudgetDetails details = new()
        {
            ResponseBody = body,
            ProblemType = problem?.Type,
            ProblemTitle = problem?.Title,
            ProblemDetail = problem?.Detail,
            Payload = payload,
            Dimension = owsReport?.Locator,
            Surface = owsReport is not null ? "wcs" : null,
            ExceptionCode = owsReport?.ExceptionCode,
            RetryAfter = receipt.RetryAfter,
            FailureReceipt = receipt,
        };

        return new HonuaRasterBudgetException(response.StatusCode, message, details);
    }

    public static void EnsureSuccess(HttpResponseMessage response, string body, string fallbackMessage)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var failure = HttpProblemResponse.Describe(response, body, HttpProblemResponse.ReasonOr(response, fallbackMessage));
        throw new HonuaCoveragesException(
            failure.StatusCode,
            failure.Message,
            new HonuaCoveragesErrorDetails
            {
                ResponseBody = body,
                ProblemType = failure.Problem?.Type,
                ProblemTitle = failure.Problem?.Title,
                ProblemDetail = failure.Problem?.Detail,
                FailureReceipt = failure.Receipt,
            });
    }

    public static HonuaRasterBudgetDetails ResolveBudgetDetails(
        HttpStatusCode statusCode,
        HonuaRasterBudgetDetails? details)
        => HonuaRasterBudgetParser.ResolveBudgetDetails(statusCode, details);
}
