// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Text.Json;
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
    internal static HonuaResponseReader Json { get; } =
        new(static (message, failure) => new HonuaFeatureServerException(message, failure));

    internal static HonuaResponseReader WriteJson { get; } = Json.AnswerToWrite();

    // The slash between a folder and a service stays a slash: some servers and proxies refuse an encoded one.
    internal static string EscapeServicePath(string serviceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        var segments = serviceId.Trim().Trim('/').Split('/');
        if (!HonuaFeatureServerClient.AreValidServiceIdSegments(segments))
        {
            throw new ArgumentException(
                "A service id must be one or more non-empty folder/name segments without '.' or '..'.",
                nameof(serviceId));
        }

        return string.Join('/', segments.Select(segment => HonuaPathSegment.Escape(segment, nameof(serviceId))));
    }

    internal static async Task<string> GetStringAsync(
        HttpClient http, string url, CancellationToken cancellationToken)
    {
        using var response = await http.GetOrFailAsync(CreateRequestUri(url), cancellationToken).ConfigureAwait(false);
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

        using var response = await http.PostReadAsync(CreateRequestUri(path), content, cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, body);
        return body;
    }

    internal static Uri CreateRequestUri(string url) => new(url, UriKind.RelativeOrAbsolute);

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
            throw CreateResponseTooLarge(response, BoundedHttpContentReader.InText(maxBytes), result.DeclaredContentLength);
        }

        return result.Text!;
    }

    internal static HonuaFeatureServerResponseTooLargeException CreateResponseTooLarge(
        HttpResponseMessage response, long maxBytes, long? declaredContentLength)
        => new(
            HonuaHttpFailure.ResponseTooLarge(response),
            RedactSensitiveQueryParameters(response.RequestMessage?.RequestUri),
            maxBytes,
            declaredContentLength);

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
        if (TryParseErrorEnvelope(body) is { } envelope)
        {
            throw new HonuaFeatureServerException(
                envelope.Message,
                HonuaHttpFailure.FromResponse(response, body, envelope.ErrorCode))
            {
                GeoServicesErrorCode = envelope.ErrorCode,
                Details = envelope.Details,
            };
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaFeatureServerException(
                HttpProblemResponse.Explain(response, body, "GeoServices request failed"),
                HonuaHttpFailure.FromResponse(response, body));
        }
    }

    internal static GeoServicesErrorEnvelope? TryParseErrorEnvelope(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out var error)
                && ServerExplanation.IsError(error)
                    ? ReadErrorEnvelope(error)
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static GeoServicesErrorEnvelope ReadErrorEnvelope(JsonElement error)
    {
        var message = ServerExplanation.OfError(error) ?? "GeoServices returned an error.";
        if (error.ValueKind == JsonValueKind.String)
        {
            return new GeoServicesErrorEnvelope(message, null, null);
        }

        int? code = error.TryGetProperty("code", out var number)
            && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var parsed)
                ? parsed
                : null;
        var details = error.TryGetProperty("details", out var lines) && lines.ValueKind == JsonValueKind.Array
            ? lines.EnumerateArray().Where(static line => line.ValueKind == JsonValueKind.String).Select(static line => line.GetString()!).ToList()
            : null;
        return new GeoServicesErrorEnvelope(message, code, details);
    }
}

internal sealed record GeoServicesErrorEnvelope(string Message, int? ErrorCode, IReadOnlyList<string>? Details);
