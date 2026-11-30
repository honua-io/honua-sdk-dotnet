// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Abstractions;

public static partial class HonuaFailureReceiptFactory
{
    /// <summary>Creates a normalized receipt from an HTTP status code and optional body or protocol code.</summary>
    public static HonuaFailureReceipt FromHttpStatus(
        int statusCode,
        string? body = null,
        string? protocolCode = null)
    {
        JsonElement? root = TryParseObject(body);
        JsonElement? source = UnwrapErrorObject(root);
        int? numericProtocol = TryParseProtocolStatus(protocolCode);
        int classificationStatus = numericProtocol ?? statusCode;
        HonuaFailureKind kind = ParseKind(GetString(source, "kind"))
            ?? ClassifyHttp(classificationStatus, statusCode);
        string? normalizedProtocol = NormalizeNonEmpty(protocolCode);
        string code = GetString(source, "machineCode")
            ?? GetString(source, "code")
            ?? (numericProtocol is null ? normalizedProtocol : null)
            ?? DefaultCode(kind);
        bool retryable = GetBoolean(source, "retryable")
            ?? (IsHttpRetryable(classificationStatus) || IsHttpRetryable(statusCode));

        return new HonuaFailureReceipt
        {
            TransportStatus = statusCode > 0 ? statusCode : null,
            ProtocolCode = normalizedProtocol,
            Kind = kind,
            Code = code,
            Retryable = retryable,
            RetryAfter = GetSeconds(source, "retryAfterSeconds"),
            CorrelationId = GetString(source, "correlationId") ?? GetString(root, "correlationId"),
            FieldErrors = ParseFieldErrors(source, root),
            ProtocolMetadata = new HonuaProtocolMetadata()
        };
    }

    /// <summary>Creates a normalized receipt from an HTTP response carrying an OGC OWS exception code.</summary>
    public static HonuaFailureReceipt FromOwsResponse(
        HttpResponseMessage response,
        string? body,
        string? exceptionCode = null)
    {
        ArgumentNullException.ThrowIfNull(response);
        HonuaFailureReceipt baseReceipt = FromHttpResponse(response, body);
        return ApplyOwsCode(baseReceipt, exceptionCode);
    }

    /// <summary>Creates a normalized receipt from an HTTP status code and OGC OWS exception code.</summary>
    public static HonuaFailureReceipt FromOwsStatus(
        int statusCode,
        string? body = null,
        string? exceptionCode = null)
    {
        HonuaFailureReceipt baseReceipt = FromHttpStatus(statusCode, body);
        return ApplyOwsCode(baseReceipt, exceptionCode);
    }

    /// <summary>Creates a normalized receipt for a client-side validation, contract, or domain failure.</summary>
    public static HonuaFailureReceipt FromClientFailure(
        HonuaFailureKind kind,
        string? code = null,
        int? transportStatus = null)
    {
        string resolvedCode = NormalizeNonEmpty(code) ?? DefaultCode(kind);
        return new HonuaFailureReceipt
        {
            TransportStatus = transportStatus is > 0 ? transportStatus : null,
            Kind = kind,
            Code = resolvedCode,
            Retryable = kind is HonuaFailureKind.Throttled or HonuaFailureKind.Unavailable,
            ProtocolMetadata = new HonuaProtocolMetadata()
        };
    }

    /// <summary>Creates a normalized receipt for a transport failure occurring before an HTTP response.</summary>
    public static HonuaFailureReceipt FromTransportFailure(int? httpStatus = null)
    {
        if (httpStatus is > 0)
        {
            return FromHttpStatus(httpStatus.Value);
        }

        return new HonuaFailureReceipt
        {
            Kind = HonuaFailureKind.Unavailable,
            Code = "transport_failure",
            Retryable = true,
            ProtocolMetadata = new HonuaProtocolMetadata()
        };
    }

    private static HonuaFailureReceipt ApplyOwsCode(HonuaFailureReceipt baseReceipt, string? exceptionCode)
    {
        string? normalized = NormalizeNonEmpty(exceptionCode);
        if (normalized is null)
        {
            return baseReceipt;
        }

        HonuaFailureKind kind = baseReceipt.Kind == HonuaFailureKind.Unknown
            ? ClassifyOwsCode(normalized)
            : baseReceipt.Kind;
        string code = string.Equals(baseReceipt.Code, DefaultCode(baseReceipt.Kind), StringComparison.Ordinal)
            ? normalized
            : baseReceipt.Code ?? normalized;

        return new HonuaFailureReceipt
        {
            TransportStatus = baseReceipt.TransportStatus,
            ProtocolCode = normalized,
            Kind = kind,
            Code = code,
            Retryable = baseReceipt.Retryable,
            RetryAfter = baseReceipt.RetryAfter,
            CorrelationId = baseReceipt.CorrelationId,
            FieldErrors = baseReceipt.FieldErrors,
            ProtocolMetadata = baseReceipt.ProtocolMetadata
        };
    }

    private static HonuaFailureKind ClassifyOwsCode(string exceptionCode)
    {
        if (exceptionCode.Equals("InvalidParameterValue", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("MissingParameterValue", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("OptionNotSupported", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("OperationNotSupported", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("InvalidUpdateSequence", StringComparison.OrdinalIgnoreCase))
        {
            return HonuaFailureKind.Validation;
        }

        if (exceptionCode.Equals("NoSuchCoverage", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("NoSuchFeature", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("NotFound", StringComparison.OrdinalIgnoreCase))
        {
            return HonuaFailureKind.NotFound;
        }

        if (exceptionCode.Equals("Unauthorized", StringComparison.OrdinalIgnoreCase))
        {
            return HonuaFailureKind.Authentication;
        }

        if (exceptionCode.Equals("Forbidden", StringComparison.OrdinalIgnoreCase))
        {
            return HonuaFailureKind.Authorization;
        }

        return HonuaFailureKind.Unknown;
    }

    private static JsonElement? UnwrapErrorObject(JsonElement? root)
    {
        if (root is { } documentRoot
            && documentRoot.TryGetProperty("error", out JsonElement error)
            && error.ValueKind == JsonValueKind.Object)
        {
            return error;
        }

        return root;
    }

    private static int? TryParseProtocolStatus(string? protocolCode) =>
        int.TryParse(protocolCode, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : null;

    private static string? NormalizeNonEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
