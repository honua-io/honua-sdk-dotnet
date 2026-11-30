// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Models;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Internal;

internal static class HonuaToolErrorSerializer
{
    internal static HonuaToolErrorDetail Serialize(Exception exception)
    {
        if (exception is HonuaAgentSafetyViolation safety)
        {
            return new HonuaToolErrorDetail
            {
                Code = safety.Code,
                Kind = "safety",
                Message = safety.Message,
                Retryable = safety.Retryable,
                Guidance = safety.Guidance,
            };
        }

        if (exception is HonuaException honuaEx && honuaEx.FailureReceipt is { } receipt)
        {
            return FromReceipt(receipt, honuaEx.Message);
        }

        return SerializeNonReceipt(exception);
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
                Message = f.Message,
            }).ToArray()
            : null;

        return new HonuaToolErrorDetail
        {
            Code = receipt.Code ?? "honua_error",
            Kind = FormatKind(receipt.Kind),
            Message = string.IsNullOrWhiteSpace(message)
                ? "Honua server returned an error."
                : HonuaJsonSanitizer.ScrubStringValue(message),
            Retryable = receipt.Retryable,
            Guidance = GuidanceForKind(receipt.Kind),
            TransportStatus = receipt.TransportStatus,
            RetryAfterSeconds = receipt.RetryAfter?.TotalSeconds,
            CorrelationId = receipt.CorrelationId,
            FieldErrors = fieldErrors,
        };
    }

    private static HonuaToolErrorDetail SerializeNonReceipt(Exception ex)
    {
        var scrubbed = HonuaJsonSanitizer.ScrubStringValue(ex.Message);
        return ex switch
        {
            TimeoutException => new HonuaToolErrorDetail
            {
                Code = "request_timeout",
                Kind = "unavailable",
                Message = string.IsNullOrWhiteSpace(scrubbed) ? "Request timed out." : scrubbed,
                Retryable = true,
                Guidance = "Retry with a smaller limit, narrower filter, or longer timeout_seconds.",
            },
            KeyNotFoundException => new HonuaToolErrorDetail
            {
                Code = "unknown_tool",
                Kind = "not_found",
                Message = scrubbed,
                Retryable = false,
                Guidance = "Call ListTools() to inspect registered tool names.",
            },
            ArgumentException => new HonuaToolErrorDetail
            {
                Code = "invalid_arguments",
                Kind = "validation",
                Message = scrubbed,
                Retryable = false,
                Guidance = "Check required arguments and value types against the tool JSON Schema.",
            },
            InvalidOperationException or NotSupportedException => new HonuaToolErrorDetail
            {
                Code = "capability_not_configured",
                Kind = "validation",
                Message = scrubbed,
                Retryable = false,
                Guidance = "Configure the required Honua SDK client on HonuaAgentClients before invoking this tool.",
            },
            HttpRequestException => new HonuaToolErrorDetail
            {
                Code = "transport_error",
                Kind = "unavailable",
                Message = string.IsNullOrWhiteSpace(scrubbed) ? "Network transport failure." : scrubbed,
                Retryable = true,
                Guidance = "Check server connectivity and retry with backoff.",
            },
            HonuaException honua => new HonuaToolErrorDetail
            {
                Code = "honua_error",
                Kind = FormatKind(honua.FailureKind),
                Message = string.IsNullOrWhiteSpace(scrubbed) ? "Honua SDK operation failed." : scrubbed,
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
    }

    private static string FormatKind(HonuaFailureKind kind) => kind switch
    {
        HonuaFailureKind.Authentication => "authentication",
        HonuaFailureKind.Authorization => "authorization",
        HonuaFailureKind.NotFound => "not_found",
        HonuaFailureKind.Validation => "validation",
        HonuaFailureKind.Conflict => "conflict",
        HonuaFailureKind.Throttled => "throttled",
        HonuaFailureKind.Unavailable => "unavailable",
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
        _ => "Inspect the error code and correlationId, or verify parameters before retrying.",
    };
}
