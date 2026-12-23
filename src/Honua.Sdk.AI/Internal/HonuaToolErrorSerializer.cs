// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaToolErrorSerializer
{
    private const string InvalidArgumentsCode = "invalid_arguments";

    internal static HonuaToolErrorDetail Serialize(Exception exception)
    {
        var detail = exception switch
        {
            HonuaAgentSafetyViolation { ViolationCode: HonuaSafetyViolationCode.InvalidArgument } invalid => new HonuaToolErrorDetail
            {
                Code = InvalidArgumentsCode,
                Kind = "validation",
                Message = invalid.Message,
                Retryable = false,
                Guidance = invalid.Guidance,
            },
            HonuaAgentSafetyViolation safety => new HonuaToolErrorDetail
            {
                Code = safety.Code,
                Kind = "safety",
                Message = safety.Message,
                Retryable = safety.Retryable,
                Guidance = safety.Guidance,
            },
            HonuaException { FailureReceipt: { } receipt } honuaEx => FromReceipt(receipt, Explain(honuaEx)),
            _ => SerializeNonReceipt(exception),
        };

        return detail with
        {
            Message = HonuaJsonSanitizer.ScrubStringValue(detail.Message),
            Guidance = HonuaJsonSanitizer.ScrubStringValue(detail.Guidance),
        };
    }

    private static string Explain(HonuaException failure)
    {
        IEnumerable<string?> details = failure is HonuaFeatureServerException { Details: { } serverDetails } ? serverDetails : [];
        return details
            .Prepend(failure.ProblemDetails?.Detail)
            .Aggregate(failure.Message, static (explanation, detail) =>
                string.IsNullOrWhiteSpace(detail) || explanation.Contains(detail, StringComparison.Ordinal)
                    ? explanation
                    : $"{explanation} {detail}".Trim());
    }

    private static HonuaToolErrorDetail FromReceipt(HonuaFailureReceipt receipt, string message)
    {
        var fieldErrors = receipt.FieldErrors.Count > 0
            ? receipt.FieldErrors.Select(static f => new HonuaToolFieldError
            {
                Code = f.Code,
                Severity = f.Severity,
                Path = f.Path,
                FieldId = f.FieldId,
                ItemIndex = f.ItemIndex,
                Message = HonuaJsonSanitizer.ScrubStringValue(f.Message),
            }).ToArray()
            : null;

        return new HonuaToolErrorDetail
        {
            Code = receipt.Code ?? "honua_error",
            Kind = FormatKind(receipt.Kind),
            Message = string.IsNullOrWhiteSpace(message) ? "Honua server returned an error." : message,
            Retryable = receipt.Retryable,
            Guidance = GuidanceForKind(receipt.Kind),
            TransportStatus = receipt.TransportStatus,
            RetryAfterSeconds = receipt.RetryAfter?.TotalSeconds,
            CorrelationId = receipt.CorrelationId,
            FieldErrors = fieldErrors,
        };
    }

    private static HonuaToolErrorDetail SerializeNonReceipt(Exception ex) => ex switch
    {
        TimeoutException => new HonuaToolErrorDetail
        {
            Code = "request_timeout",
            Kind = "unavailable",
            Message = string.IsNullOrWhiteSpace(ex.Message) ? "Request timed out." : ex.Message,
            Retryable = true,
            Guidance = "Retry with a smaller limit, narrower filter, or longer timeout_seconds.",
        },
        KeyNotFoundException => new HonuaToolErrorDetail
        {
            Code = "unknown_tool",
            Kind = "not_found",
            Message = ex.Message,
            Retryable = false,
            Guidance = "Call ListTools() to inspect registered tool names.",
        },
        ArgumentException => new HonuaToolErrorDetail
        {
            Code = InvalidArgumentsCode,
            Kind = "validation",
            Message = ex.Message,
            Retryable = false,
            Guidance = "Check required arguments and value types against the tool JSON Schema.",
        },
        InvalidOperationException or NotSupportedException => new HonuaToolErrorDetail
        {
            Code = "capability_not_configured",
            Kind = "validation",
            Message = ex.Message,
            Retryable = false,
            Guidance = "Configure the required Honua SDK client on HonuaAgentClients before invoking this tool.",
        },
        HttpRequestException => new HonuaToolErrorDetail
        {
            Code = "transport_error",
            Kind = "unavailable",
            Message = string.IsNullOrWhiteSpace(ex.Message) ? "Network transport failure." : ex.Message,
            Retryable = true,
            Guidance = "Check server connectivity and retry with backoff.",
        },
        HonuaException honua => new HonuaToolErrorDetail
        {
            Code = "honua_error",
            Kind = FormatKind(honua.FailureKind),
            Message = Explain(honua) is { Length: > 0 } explanation ? explanation : "Honua SDK operation failed.",
            Retryable = honua.Retryable,
            Guidance = GuidanceForKind(honua.FailureKind),
            TransportStatus = honua.HttpStatus,
        },
        _ => new HonuaToolErrorDetail
        {
            Code = "internal_error",
            Kind = "unknown",
            Message = "Tool execution failed.",
            Retryable = false,
            Guidance = GuidanceForKind(HonuaFailureKind.Unknown),
        },
    };

    private static string FormatKind(HonuaFailureKind kind) => kind switch
    {
        HonuaFailureKind.Authentication => "authentication",
        HonuaFailureKind.Authorization => "authorization",
        HonuaFailureKind.NotFound => "not_found",
        HonuaFailureKind.Validation => "validation",
        HonuaFailureKind.Conflict => "conflict",
        HonuaFailureKind.Throttled => "throttled",
        HonuaFailureKind.Unavailable => "unavailable",
        HonuaFailureKind.Timeout => "timeout",
        HonuaFailureKind.Transport => "transport",
        HonuaFailureKind.Server => "server",
        HonuaFailureKind.InvalidResponse => "invalid_response",
        HonuaFailureKind.Configuration => "configuration",
        _ => "unknown",
    };

    private static string GuidanceForKind(HonuaFailureKind kind) => kind switch
    {
        HonuaFailureKind.Authentication => "Provide valid credentials or refresh the authentication token before retrying.",
        HonuaFailureKind.Authorization => "Verify the caller has permission for this service, layer, or admin operation.",
        HonuaFailureKind.NotFound => "Verify the service_id, layer_id, scene_id, or process_id using a discovery tool first.",
        HonuaFailureKind.Validation => "Inspect the error message and fieldErrors, then adjust arguments to match the schema.",
        HonuaFailureKind.Conflict => "Refresh the target resource state or supply a unique key before retrying.",
        HonuaFailureKind.Throttled => "Wait for retryAfterSeconds before retrying or reduce request frequency.",
        HonuaFailureKind.Unavailable => "The server is temporarily unavailable; retry with backoff if retryable is true.",
        HonuaFailureKind.Timeout => "Retry with a smaller limit, narrower filter, or longer timeout_seconds.",
        HonuaFailureKind.Transport => "Check server connectivity and retry with backoff.",
        HonuaFailureKind.Server => "The server failed while handling the request; report the correlationId if it repeats.",
        HonuaFailureKind.InvalidResponse => "The server sent an answer that could not be read; check that the address is a Honua server.",
        HonuaFailureKind.Configuration => "Correct the Honua client configuration before retrying.",
        _ => "Inspect the error code and correlationId, or verify parameters before retrying.",
    };
}
