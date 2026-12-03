// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Cog.Internal;

internal static class CogErrorParser
{
    internal static async Task<HonuaException> CreateHttpExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        var receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body);

        if (response.StatusCode is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.TooManyRequests)
        {
            return CreateBudgetException(response, body, receipt);
        }

        if (response.StatusCode == HttpStatusCode.NotImplemented)
        {
            return CreateUnsupportedCapabilityException(response, body, receipt);
        }

        var detail = TryParseProblemDetail(body);
        var message = detail.Detail ?? detail.Title ?? $"COG request failed with HTTP {(int)response.StatusCode}.";
        var code = receipt.Code ?? $"http-{(int)response.StatusCode}";
        return new HonuaCogException(
            code,
            message,
            new HonuaCogErrorDetails
            {
                StatusCode = response.StatusCode,
                ResponseBody = body,
                ProblemType = detail.Type,
                ProblemTitle = detail.Title,
                ProblemDetail = detail.Detail,
                FailureReceipt = receipt,
            });
    }

    private static HonuaCogBudgetException CreateBudgetException(
        HttpResponseMessage response,
        string body,
        HonuaFailureReceipt receipt)
    {
        var payload = TryDeserializeBudget(body);
        var jsonElement = TryParseJsonElement(body);
        var retryAfterSeconds = payload?.RetryAfterSeconds ?? ParseRetryAfterSeconds(response);
        var promotion = MapPromotion(payload?.Promotion);
        var defaultMessage = response.StatusCode == HttpStatusCode.TooManyRequests
            ? "COG request exceeded server concurrency limits."
            : "COG request exceeded the synchronous raster budget.";

        return new HonuaCogBudgetException(
            response.StatusCode,
            payload?.Detail ?? payload?.Title ?? defaultMessage,
            new HonuaCogBudgetDiagnostics
            {
                BaseDetails = new HonuaRasterBudgetDetails
                {
                    ResponseBody = body,
                    ProblemType = payload?.Type,
                    ProblemTitle = payload?.Title,
                    ProblemDetail = payload?.Detail,
                    Payload = jsonElement,
                },
                Code = payload?.Code ?? receipt.Code,
                Surface = payload?.Surface,
                Operation = payload?.Operation,
                Dimension = payload?.Dimension,
                Requested = payload?.Requested,
                Limit = payload?.Limit,
                RetryAfterSeconds = retryAfterSeconds,
                Promotion = promotion,
                FailureReceipt = receipt,
            });
    }

    private static HonuaCogUnsupportedCapabilityException CreateUnsupportedCapabilityException(
        HttpResponseMessage response,
        string body,
        HonuaFailureReceipt receipt)
    {
        var payload = TryDeserializeUnsupported(body);
        var disposition = ParseDisposition(payload?.Disposition);
        var code = payload?.Code ?? "COG_UNSUPPORTED_CAPABILITY";
        var message = payload?.Detail ?? payload?.Title ?? "COG source is not supported for direct managed serving.";
        var promotion = MapPromotion(payload?.Promotion) ?? new CogPromotionHint
        {
            ProcessId = CogSupportMatrix.DefaultPromotionProcessId,
            SubmitUrl = CogPromotionHint.BuildExecutionUrl(CogSupportMatrix.DefaultPromotionProcessId),
            Guidance = "Promote this raster to an asynchronous GDAL geoprocessing job.",
        };

        return new HonuaCogUnsupportedCapabilityException(
            code,
            message,
            new HonuaCogUnsupportedDetails
            {
                Disposition = disposition,
                Promotion = promotion,
                ErrorDetails = new HonuaCogErrorDetails
                {
                    StatusCode = response.StatusCode,
                    ResponseBody = body,
                    ProblemType = payload?.Type,
                    ProblemTitle = payload?.Title,
                    ProblemDetail = payload?.Detail,
                    FailureReceipt = receipt,
                },
            });
    }

    private static CogPromotionHint? MapPromotion(CogPromotionHintPayload? payload)
    {
        if (payload is null || string.IsNullOrWhiteSpace(payload.ProcessId))
        {
            return null;
        }

        var processId = payload.ProcessId.Trim();
        var submitUrl = string.IsNullOrWhiteSpace(payload.SubmitUrl)
            ? CogPromotionHint.BuildExecutionUrl(processId)
            : payload.SubmitUrl.Trim();
        var guidance = string.IsNullOrWhiteSpace(payload.Guidance)
            ? "Promote this raster to an asynchronous OGC Processes job."
            : payload.Guidance.Trim();

        return new CogPromotionHint
        {
            ProcessId = processId,
            SubmitUrl = submitUrl,
            Guidance = guidance,
        };
    }

    private static CogSupportDisposition ParseDisposition(string? raw)
        => !string.IsNullOrWhiteSpace(raw) && Enum.TryParse<CogSupportDisposition>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : CogSupportDisposition.UnsupportedOutputFormat;

    private static CogBudgetProblemPayload? TryDeserializeBudget(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(body, CogJsonContext.Default.CogBudgetProblemPayload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CogUnsupportedCapabilityProblemPayload? TryDeserializeUnsupported(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(body, CogJsonContext.Default.CogUnsupportedCapabilityProblemPayload);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? TryParseJsonElement(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (string? Type, string? Title, string? Detail) TryParseProblemDetail(string body)
    {
        var element = TryParseJsonElement(body);
        if (element is not { ValueKind: JsonValueKind.Object } root)
        {
            return (null, null, null);
        }

        return (
            ReadString(root, "type"),
            ReadString(root, "title"),
            ReadString(root, "detail") ?? ReadString(root, "message"));
    }

    private static string? ReadString(JsonElement root, string name)
        => root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static int? ParseRetryAfterSeconds(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta is { } delta)
        {
            return ClampRetryAfterSeconds(delta);
        }

        if (retryAfter.Date is { } date)
        {
            return ClampRetryAfterSeconds(date - DateTimeOffset.UtcNow);
        }

        return null;
    }

    private static int ClampRetryAfterSeconds(TimeSpan remaining)
    {
        var seconds = Math.Ceiling(remaining.TotalSeconds);
        if (seconds <= 0)
        {
            return 0;
        }

        return seconds >= int.MaxValue ? int.MaxValue : (int)seconds;
    }
}
