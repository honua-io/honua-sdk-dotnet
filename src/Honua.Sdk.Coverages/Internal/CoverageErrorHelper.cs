// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Wcs.Parsing;

namespace Honua.Sdk.Coverages.Internal;

internal static partial class CoverageErrorHelper
{
    private static readonly HashSet<string> RasterProblemTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "https://honua.io/problems/raster-budget-exceeded",
        "https://honua.io/problems/raster-concurrency-exceeded",
    };

    private static readonly HashSet<string> RasterProblemCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "RASTER_BUDGET_EXCEEDED",
        "RASTER_CONCURRENCY_EXCEEDED",
    };

    private static readonly HashSet<string> RasterSurfaces = new(StringComparer.OrdinalIgnoreCase)
    {
        "imageserver",
        "wms",
        "ogc-coverages",
        "wcs",
        "cog",
        "zarr",
        "elevation",
        "raster",
    };

    public static bool IsBudgetExceeded(HttpStatusCode statusCode, string? body = null)
    {
        if (statusCode == HttpStatusCode.RequestEntityTooLarge)
        {
            return true;
        }

        if (statusCode != HttpStatusCode.TooManyRequests)
        {
            return false;
        }

        JsonElement? payload = TryParseJsonPayload(body);
        if (payload is { ValueKind: JsonValueKind.Object } root)
        {
            return IsRasterProblemObject(root);
        }

        return WcsXmlParser.TryParseExceptionReport(body) is not null;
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
        JsonElement? payload = TryParseJsonPayload(body);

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

    public static HonuaRasterBudgetDetails ResolveBudgetDetails(
        HttpStatusCode statusCode,
        HonuaRasterBudgetDetails? details)
    {
        HonuaRasterBudgetDetails input = details ?? new HonuaRasterBudgetDetails();
        JsonElement? payload = input.Payload ?? TryParseJsonPayload(input.ResponseBody);
        HonuaRasterBudgetDetails withPayload = input.Payload is null && payload is not null
            ? input with { Payload = payload }
            : input;

        if (payload is not { ValueKind: JsonValueKind.Object } root)
        {
            return withPayload.Code is not null
                ? withPayload
                : withPayload with { Code = DefaultBudgetCode(statusCode) };
        }

        JsonElement? geoError = TryGetGeoServicesError(root);
        return geoError is { } errorObj
            ? ResolveGeoServicesDetails(statusCode, withPayload, errorObj)
            : ResolveProblemDetails(statusCode, withPayload, root);
    }

    private static HonuaRasterBudgetDetails ResolveProblemDetails(
        HttpStatusCode statusCode,
        HonuaRasterBudgetDetails input,
        JsonElement root)
    {
        HonuaRasterPromotionHint? promotion = input.Promotion ?? ParsePromotionElement(root);
        TimeSpan? retryAfter = input.RetryAfter ?? TryGetRetryAfterSeconds(root);
        string code = input.Code
            ?? GetOptionalString(root, "code")
            ?? DefaultBudgetCode(statusCode);

        return input with
        {
            Dimension = input.Dimension ?? GetOptionalString(root, "dimension"),
            Requested = input.Requested ?? GetOptionalInt64(root, "requested"),
            Limit = input.Limit ?? GetOptionalInt64(root, "limit"),
            Surface = input.Surface ?? GetOptionalString(root, "surface"),
            Operation = input.Operation ?? GetOptionalString(root, "operation"),
            Code = code,
            RetryAfter = retryAfter,
            Promotion = promotion,
        };
    }

    private static HonuaRasterBudgetDetails ResolveGeoServicesDetails(
        HttpStatusCode statusCode,
        HonuaRasterBudgetDetails input,
        JsonElement errorObj)
    {
        ParsedGeoServicesBreach parsed = ParseGeoServicesDetailStrings(errorObj);
        return input with
        {
            Dimension = input.Dimension ?? parsed.Dimension,
            Requested = input.Requested ?? parsed.Requested,
            Limit = input.Limit ?? parsed.Limit,
            Surface = input.Surface ?? "imageserver",
            Code = input.Code ?? DefaultBudgetCode(statusCode),
            Promotion = input.Promotion ?? parsed.Promotion,
        };
    }

    private static string DefaultBudgetCode(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.TooManyRequests
            ? "RASTER_CONCURRENCY_EXCEEDED"
            : "RASTER_BUDGET_EXCEEDED";

    private static bool IsRasterProblemObject(JsonElement root)
    {
        string? type = GetOptionalString(root, "type");
        if (type is not null && RasterProblemTypes.Contains(type))
        {
            return true;
        }

        string? code = GetOptionalString(root, "code");
        if (code is not null && RasterProblemCodes.Contains(code))
        {
            return true;
        }

        string? surface = GetOptionalString(root, "surface");
        if (surface is not null && RasterSurfaces.Contains(surface))
        {
            return true;
        }

        if (root.TryGetProperty("dimension", out _) || root.TryGetProperty("promotion", out _))
        {
            return true;
        }

        if (TryGetGeoServicesError(root) is { } errorObj)
        {
            ParsedGeoServicesBreach parsed = ParseGeoServicesDetailStrings(errorObj);
            return parsed.Dimension is not null || parsed.Promotion is not null;
        }

        return false;
    }

    private static JsonElement? TryGetGeoServicesError(JsonElement root) =>
        root.TryGetProperty("error", out JsonElement candidate) && candidate.ValueKind == JsonValueKind.Object
            ? candidate
            : null;

    private static HonuaRasterPromotionHint? ParsePromotionElement(JsonElement root)
    {
        if (!root.TryGetProperty("promotion", out JsonElement promo) || promo.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? submitUrl = GetOptionalString(promo, "submitUrl") ?? GetOptionalString(promo, "submit_url");
        string? processId = GetOptionalString(promo, "processId")
            ?? GetOptionalString(promo, "process_id")
            ?? HonuaRasterPromotionHint.TryExtractProcessId(submitUrl);
        string? guidance = GetOptionalString(promo, "guidance");

        if (processId is null && submitUrl is null && guidance is null)
        {
            return null;
        }

        return new HonuaRasterPromotionHint
        {
            ProcessId = processId,
            SubmitUrl = submitUrl,
            Guidance = guidance,
        };
    }

    private static ParsedGeoServicesBreach ParseGeoServicesDetailStrings(JsonElement errorObj)
    {
        if (!errorObj.TryGetProperty("details", out JsonElement details) || details.ValueKind != JsonValueKind.Array)
        {
            return default;
        }

        GeoServicesBreachAccumulator state = new();
        foreach (JsonElement item in details.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                state.Consume(item.GetString());
            }
        }

        return state.Build();
    }

    private static JsonElement? TryParseJsonPayload(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetOptionalString(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out JsonElement prop) || prop.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string? value = prop.GetString();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static long? GetOptionalInt64(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out JsonElement prop) || prop.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        if (prop.TryGetInt64(out long longValue))
        {
            return longValue;
        }

        if (prop.TryGetDouble(out double doubleValue)
            && double.IsFinite(doubleValue)
            && doubleValue == Math.Truncate(doubleValue)
            && doubleValue is >= long.MinValue and <= long.MaxValue)
        {
            return (long)doubleValue;
        }

        return null;
    }

    private static TimeSpan? TryGetRetryAfterSeconds(JsonElement obj)
    {
        if (!obj.TryGetProperty("retryAfterSeconds", out JsonElement prop) || prop.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        return prop.TryGetDouble(out double seconds) && double.IsFinite(seconds) && seconds >= 0
            ? TimeSpan.FromSeconds(seconds)
            : null;
    }

    [GeneratedRegex(@"dimension=([^;\s]+);\s*requested=(\d+);\s*limit=(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex BreachDetailRegex();

    private readonly record struct ParsedGeoServicesBreach(
        string? Dimension,
        long? Requested,
        long? Limit,
        HonuaRasterPromotionHint? Promotion);

    private struct GeoServicesBreachAccumulator
    {
        private string? _dimension;
        private long? _requested;
        private long? _limit;
        private string? _submitUrl;
        private string? _guidance;

        public void Consume(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            Match breach = BreachDetailRegex().Match(text);
            if (breach.Success)
            {
                _dimension = breach.Groups[1].Value;
                _requested = long.Parse(breach.Groups[2].Value, CultureInfo.InvariantCulture);
                _limit = long.Parse(breach.Groups[3].Value, CultureInfo.InvariantCulture);
                return;
            }

            if (text.StartsWith("promotion=", StringComparison.Ordinal))
            {
                string trimmedUrl = text["promotion=".Length..].Trim();
                _submitUrl = trimmedUrl.Length > 0 ? trimmedUrl : null;
                return;
            }

            if (_submitUrl is not null && _guidance is null)
            {
                _guidance = text.Trim();
            }
        }

        public readonly ParsedGeoServicesBreach Build()
        {
            HonuaRasterPromotionHint? promotion = _submitUrl is not null || _guidance is not null
                ? new HonuaRasterPromotionHint
                {
                    ProcessId = HonuaRasterPromotionHint.TryExtractProcessId(_submitUrl),
                    SubmitUrl = _submitUrl,
                    Guidance = _guidance,
                }
                : null;

            return new ParsedGeoServicesBreach(_dimension, _requested, _limit, promotion);
        }
    }
}
