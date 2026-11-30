// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Portal;

internal static class PortalHttpErrorHelper
{
    internal static async Task<string> SendAndReadBodyAsync(
        HttpClient httpClient,
        HttpRequestMessage request,
        long maxResponseBytes,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        string body;
        try
        {
            body = await GeoServicesHttp.ReadStringWithLimitAsync(
                response,
                maxResponseBytes,
                cancellationToken).ConfigureAwait(false);
        }
        catch (HonuaFeatureServerResponseTooLargeException ex)
        {
            throw new HonuaPortalException(ex.StatusCode, ex.Message, null, ex);
        }

        EnsurePortalSuccess(response, body);
        return body;
    }

    internal static PortalTokenCredential ParseTokenCredential(string body)
    {
        GenerateTokenWireResponse wire;
        try
        {
            wire = JsonSerializer.Deserialize(body, PortalJsonContext.Default.GenerateTokenWireResponse)
                ?? throw new HonuaPortalException(HttpStatusCode.OK, "Portal generateToken response was empty.");
        }
        catch (JsonException ex)
        {
            throw new HonuaPortalException(HttpStatusCode.OK, "Failed to deserialize Portal generateToken response.", null, ex);
        }

        if (string.IsNullOrEmpty(wire.Token))
        {
            throw new HonuaPortalException(HttpStatusCode.OK, "Portal generateToken response did not include a non-empty token.");
        }

        if (wire.Expires is null or < 0)
        {
            throw new HonuaPortalException(
                HttpStatusCode.OK,
                "Portal generateToken response did not include a valid Unix-millisecond expires timestamp.");
        }

        return new PortalTokenCredential
        {
            Token = wire.Token,
            Expires = wire.Expires.Value,
            Ssl = wire.Ssl ?? true,
        };
    }

    internal static T DeserializeOrThrow<T>(string body, JsonTypeInfo<T> typeInfo, string errorMessage)
    {
        try
        {
            return JsonSerializer.Deserialize(body, typeInfo)
                ?? throw new HonuaPortalException(HttpStatusCode.OK, errorMessage, body);
        }
        catch (JsonException ex)
        {
            throw new HonuaPortalException(HttpStatusCode.OK, errorMessage, body, ex);
        }
    }

    private static void EnsurePortalSuccess(HttpResponseMessage response, string body)
    {
        var envelopeError = !string.IsNullOrWhiteSpace(body)
            ? TryExtractPortalError(body, response)
            : null;

        if (response.IsSuccessStatusCode)
        {
            if (envelopeError is not null)
            {
                throw envelopeError;
            }

            return;
        }

        if (envelopeError is not null)
        {
            throw new HonuaPortalException(
                response.StatusCode,
                envelopeError.Message,
                body,
                envelopeError.PortalErrorCode,
                envelopeError.Details,
                envelopeError.FailureReceipt)
            {
                RetryAfter = envelopeError.RetryAfter,
            };
        }

        var message = TryExtractFallbackMessage(body) ?? response.ReasonPhrase ?? "Portal request failed.";
        throw new HonuaPortalException(
            response.StatusCode,
            message,
            body,
            portalErrorCode: null,
            details: null,
            failureReceipt: HonuaFailureReceiptFactory.FromHttpResponse(response, body))
        {
            RetryAfter = TryGetRetryAfter(response),
        };
    }

    private static HonuaPortalException? TryExtractPortalError(string body, HttpResponseMessage response)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("error", out var errorElement) ||
                errorElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var message = ReadOptionalString(errorElement, "message") ?? "Portal returned an error.";
            int? portalCode = null;
            var statusCode = response.StatusCode;
            if (errorElement.TryGetProperty("code", out var codeProp) && codeProp.TryGetInt32(out var parsedCode))
            {
                portalCode = parsedCode;
                statusCode = GeoServicesHttp.MapErrorCodeToStatus(parsedCode, response.StatusCode);
            }

            var details = ReadDetails(errorElement);
            return new HonuaPortalException(
                statusCode,
                message,
                body,
                portalCode,
                details,
                HonuaFailureReceiptFactory.FromHttpResponse(response, body, portalCode))
            {
                RetryAfter = TryGetRetryAfter(response),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<string>? ReadDetails(JsonElement errorElement)
    {
        if (!errorElement.TryGetProperty("details", out var detailsProp) ||
            detailsProp.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var details = new List<string>();
        foreach (var entry in detailsProp.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String)
            {
                details.Add(entry.GetString()!);
            }
        }

        return details;
    }

    private static string? TryExtractFallbackMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? ReadOptionalString(doc.RootElement, "message")
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadOptionalString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var value = prop.GetString();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static TimeSpan? TryGetRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta is TimeSpan delta)
        {
            return delta;
        }

        if (retryAfter.Date is DateTimeOffset date)
        {
            var remaining = date - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        return null;
    }
}
