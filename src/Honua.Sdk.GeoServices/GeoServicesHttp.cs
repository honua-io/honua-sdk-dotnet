// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;

namespace Honua.Sdk.GeoServices;

/// <summary>
/// Shared GeoServices HTTP helpers: form-POST, GET, and the GeoServices
/// <c>{ error: { code, message, details[] } }</c> envelope handling used by all
/// GeoServices clients (FeatureServer, NAServer routing, ImageServer, GeometryServer).
/// </summary>
internal static class GeoServicesHttp
{
    internal static async Task<string> GetStringAsync(
        HttpClient http, string url, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return body;
    }

    internal static async Task<string> PostFormAsync(
        HttpClient http,
        string path,
        IEnumerable<(string Key, string? Value)> parameters,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(
            parameters
                .Where(parameter => !string.IsNullOrWhiteSpace(parameter.Value))
                .Select(parameter => new KeyValuePair<string, string>(parameter.Key, parameter.Value!)));

        using var response = await http.PostAsync(CreateRequestUri(path), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return body;
    }

    internal static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);

    internal static Uri ResolveRequestUri(Uri? baseAddress, string relativePath)
    {
        if (baseAddress is null)
        {
            return new Uri(relativePath, UriKind.RelativeOrAbsolute);
        }

        var prefix = baseAddress.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return new Uri($"{prefix}/{relativePath.TrimStart('/')}", UriKind.Absolute);
    }

    internal static string BuildServicePath(string serviceId, string serviceType)
    {
        if (string.IsNullOrWhiteSpace(serviceId))
        {
            throw new ArgumentException("Service identifier is required.", nameof(serviceId));
        }

        var segments = serviceId.Trim().Trim('/').Split('/');
        if (!HonuaFeatureServerClient.AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException(
                "A service id must be one or more non-empty folder/name segments without '.' or '..'.",
                nameof(serviceId));
        }

        var escaped = string.Join('/', segments.Select(Uri.EscapeDataString));
        return $"rest/services/{escaped}/{serviceType}";
    }

    internal static T DeserializeOrThrow<T>(string body, JsonTypeInfo<T> typeInfo, string contextLabel)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize(body, typeInfo);
            if (parsed is not null)
            {
                return parsed;
            }
        }
        catch (JsonException ex)
        {
            throw new HonuaFeatureServerException(
                HttpStatusCode.InternalServerError,
                $"Invalid JSON returned for {contextLabel}.",
                body,
                ex);
        }

        throw new HonuaFeatureServerException(
            HttpStatusCode.InternalServerError,
            $"Empty JSON payload returned for {contextLabel}.",
            body);
    }

    private static readonly HashSet<string> SensitiveQueryParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "token",
        "api_key",
        "access_token",
        "key",
    };

    /// <summary>
    /// Reads a response body as a string without buffering more than <paramref name="maxBytes"/> bytes.
    /// A declared <c>Content-Length</c> over the ceiling is refused before the body is read; a body that
    /// streams past it is abandoned at the first chunk that would cross it. Mirrors honua-server's
    /// <c>MigrationHttpContentReader.ReadStringWithLimitAsync</c>, including charset and BOM handling.
    /// </summary>
    internal static async Task<string> ReadStringWithLimitAsync(
        HttpResponseMessage response, long maxBytes, CancellationToken cancellationToken)
    {
        var result = await BoundedHttpContentReader
            .TryReadStringAsync(response.Content, maxBytes, cancellationToken)
            .ConfigureAwait(false);
        if (result.Exceeded)
        {
            throw new HonuaFeatureServerResponseTooLargeException(
                response.StatusCode,
                RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
                maxBytes,
                result.DeclaredContentLength);
        }

        return result.Text!;
    }

    internal static Uri? RedactSensitiveQueryParameters(Uri? uri)
    {
        if (uri is null)
        {
            return null;
        }

        var original = uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString;
        var queryIndex = original.IndexOf('?', StringComparison.Ordinal);
        if (queryIndex < 0)
        {
            return uri;
        }

        var fragmentOffset = original.AsSpan(queryIndex + 1).IndexOf('#');
        var fragmentIndex = fragmentOffset >= 0 ? queryIndex + 1 + fragmentOffset : -1;
        var prefix = original[..queryIndex];
        var query = fragmentIndex >= 0
            ? original[(queryIndex + 1)..fragmentIndex]
            : original[(queryIndex + 1)..];
        var fragment = fragmentIndex >= 0 ? original[fragmentIndex..] : string.Empty;

        if (query.Length == 0)
        {
            return uri;
        }

        var segments = query.Split('&');
        var redacted = false;
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length == 0)
            {
                continue;
            }

            var eqIndex = segment.IndexOf('=', StringComparison.Ordinal);
            var rawKey = eqIndex >= 0 ? segment[..eqIndex] : segment;
            var decodedKey = DecodeQueryName(rawKey);
            if (SensitiveQueryParameters.Contains(decodedKey))
            {
                segments[i] = $"{rawKey}=REDACTED";
                redacted = true;
            }
        }

        if (!redacted)
        {
            return uri;
        }

        var rebuilt = $"{prefix}?{string.Join('&', segments)}{fragment}";
        return new Uri(rebuilt, uri.IsAbsoluteUri ? UriKind.Absolute : UriKind.Relative);
    }

    private static string DecodeQueryName(string rawKey)
    {
        try
        {
            return Uri.UnescapeDataString(rawKey.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return rawKey;
        }
    }

    internal static void EnsureSuccess(HttpResponseMessage response, string body)
    {
        if (response.IsSuccessStatusCode)
        {
            if (!string.IsNullOrWhiteSpace(body) && TryExtractGeoServicesError(body, response) is { } error)
            {
                throw error;
            }

            return;
        }

        var errorMessage = TryExtractErrorMessage(body) ?? response.ReasonPhrase ?? "GeoServices request failed";
        throw new HonuaFeatureServerException(
            response.StatusCode,
            errorMessage,
            body,
            null,
            null,
            failureReceipt: Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpResponse(response, body))
        {
            RetryAfter = TryGetRetryAfter(response)
        };
    }

    internal static TimeSpan? TryGetRetryAfter(HttpResponseMessage response)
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

    internal static GeoServicesErrorEnvelope? TryParseErrorEnvelope(string body, HttpResponseMessage response)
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

            var message = "GeoServices returned an error.";
            int? errorCode = null;
            List<string>? details = null;
            var statusCode = response.StatusCode;

            if (errorElement.TryGetProperty("message", out var msgProp) &&
                msgProp.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(msgProp.GetString()))
            {
                message = msgProp.GetString()!;
            }

            if (errorElement.TryGetProperty("code", out var codeProp) &&
                codeProp.TryGetInt32(out var parsedCode))
            {
                errorCode = parsedCode;
                statusCode = MapErrorCodeToStatus(parsedCode, response.StatusCode);
            }

            if (errorElement.TryGetProperty("details", out var detailsProp) &&
                detailsProp.ValueKind == JsonValueKind.Array)
            {
                details = [];
                foreach (var item in detailsProp.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        details.Add(item.GetString()!);
                    }
                }
            }

            return new GeoServicesErrorEnvelope(
                statusCode,
                message,
                errorCode,
                details,
                Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromHttpResponse(response, body, errorCode),
                TryGetRetryAfter(response));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static HonuaFeatureServerException? TryExtractGeoServicesError(string body, HttpResponseMessage response)
    {
        if (TryParseErrorEnvelope(body, response) is not { } envelope)
        {
            return null;
        }

        return new HonuaFeatureServerException(
            envelope.StatusCode,
            envelope.Message,
            body,
            envelope.ErrorCode,
            envelope.Details,
            envelope.FailureReceipt)
        {
            RetryAfter = envelope.RetryAfter
        };
    }

    internal static bool IsJsonMediaType(string? mediaType)
        => string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase)
           || string.Equals(mediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase);

    // GeoServices error codes are their own code space (e.g. 4001); only 100-599 maps to an HTTP status.
    internal static HttpStatusCode MapErrorCodeToStatus(int errorCode, HttpStatusCode transportStatus)
        => errorCode is >= 100 and <= 599 ? (HttpStatusCode)errorCode : transportStatus;

    internal static string? TryExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (doc.RootElement.TryGetProperty("error", out var errorElement) &&
                errorElement.ValueKind == JsonValueKind.Object &&
                errorElement.TryGetProperty("message", out var msg) &&
                msg.ValueKind == JsonValueKind.String)
            {
                return msg.GetString();
            }

            if (doc.RootElement.TryGetProperty("message", out var topMsg) &&
                topMsg.ValueKind == JsonValueKind.String)
            {
                return topMsg.GetString();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return null;
    }
}

internal readonly record struct GeoServicesErrorEnvelope(
    HttpStatusCode StatusCode,
    string Message,
    int? ErrorCode,
    IReadOnlyList<string>? Details,
    Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt,
    TimeSpan? RetryAfter);
