// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions;

public static partial class HonuaFailureReceiptFactory
{
    /// <summary>Creates a normalized receipt from an HTTP status code and optional body or protocol code.</summary>
    public static HonuaFailureReceipt FromHttpStatus(
        int statusCode,
        string? body = null,
        string? protocolCode = null) =>
        BuildHttpReceipt(new HttpReceiptInput
        {
            TransportStatus = statusCode,
            Body = body,
            ProtocolCode = protocolCode,
        });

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
            Retryable = kind is HonuaFailureKind.Throttled or HonuaFailureKind.Unavailable
                or HonuaFailureKind.Timeout or HonuaFailureKind.Transport,
            ProtocolMetadata = HonuaProtocolMetadata.Empty
        };
    }

    /// <summary>Creates a normalized receipt for a transport failure occurring before an HTTP response.</summary>
    public static HonuaFailureReceipt FromTransportFailure(int? httpStatus = null)
    {
        if (httpStatus is > 0)
        {
            return FromHttpStatus(httpStatus.Value);
        }

        return FromClientFailure(HonuaFailureKind.Transport);
    }

    private static HonuaFailureReceipt BuildHttpReceipt(HttpReceiptInput input)
    {
        JsonElement? root = TryParseObject(input.Body);
        JsonElement? source = UnwrapErrorObject(root);
        int? numericProtocol = TryParseProtocolStatus(input.ProtocolCode);
        int classificationStatus = numericProtocol is >= 100 and < 600 ? numericProtocol.Value : input.TransportStatus;
        HonuaFailureKind kind = ParseKind(GetString(source, "kind"))
            ?? ClassifyHttp(classificationStatus, input.TransportStatus);
        string? normalizedProtocol = NormalizeNonEmpty(input.ProtocolCode);
        string code = GetString(source, "machineCode")
            ?? GetString(source, "code")
            ?? (numericProtocol is null ? normalizedProtocol : null)
            ?? DefaultCode(kind);
        bool? headerRetryable = input.Response is { } resp
            ? ParseBoolean(FirstHeader(resp.Headers, "Honua-Retryable", "Honua-Error-Retryable"))
            : null;
        bool? declaredRetryable = headerRetryable == false ? false : GetBoolean(source, "retryable") ?? headerRetryable;
        bool retryable = declaredRetryable
            ?? (IsHttpRetryable(classificationStatus) || IsHttpRetryable(input.TransportStatus));

        return new HonuaFailureReceipt
        {
            TransportStatus = input.TransportStatus > 0 ? input.TransportStatus : null,
            ProtocolCode = normalizedProtocol,
            Kind = kind,
            Code = code,
            Retryable = retryable,
            WriteMayHaveCommitted = HttpWriteOutcome.EarlierReplyWasLost(input.Response?.RequestMessage)
                || (declaredRetryable != true
                    && HttpWriteOutcome.MayHaveCommitted(input.Response?.RequestMessage, classificationStatus)),
            RetryAfter = ResolveHttpRetryAfter(source, input.Response),
            CorrelationId = ResolveHttpCorrelationId(source, root, input.Response),
            FieldErrors = ParseFieldErrors(source, root),
            ProtocolMetadata = input.Response is { } metaResp
                ? new HonuaProtocolMetadata { Initial = CopyHeaders(metaResp) }
                : HonuaProtocolMetadata.Empty
        };
    }

    private static TimeSpan? ResolveHttpRetryAfter(JsonElement? source, HttpResponseMessage? response) =>
        (source is { } error ? RetryAfterSeconds.Read(error) : null)
            ?? (response is not null ? ParseRetryAfter(response.Headers.RetryAfter) : null);

    private static string? ResolveHttpCorrelationId(
        JsonElement? source,
        JsonElement? root,
        HttpResponseMessage? response) =>
        GetString(source, "correlationId")
            ?? GetString(root, "correlationId")
            ?? (response is not null
                ? FirstHeader(response.Headers, "X-Correlation-ID", "Honua-Request-Id", "X-Request-Id", "Honua-Correlation-Id")
                : null);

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

        bool refused = kind is not (HonuaFailureKind.Unknown or HonuaFailureKind.Server) && baseReceipt.TransportStatus is < 300;
        return baseReceipt with
        {
            ProtocolCode = normalized,
            Kind = kind,
            Code = code,
            WriteMayHaveCommitted = baseReceipt.WriteMayHaveCommitted && !refused,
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

        if (exceptionCode.Equals("NoApplicableCode", StringComparison.OrdinalIgnoreCase)
            || exceptionCode.Equals("OperationProcessingFailed", StringComparison.OrdinalIgnoreCase))
        {
            return HonuaFailureKind.Server;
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

    private readonly record struct HttpReceiptInput
    {
        public required int TransportStatus { get; init; }
        public string? Body { get; init; }
        public string? ProtocolCode { get; init; }
        public HttpResponseMessage? Response { get; init; }
    }
}
