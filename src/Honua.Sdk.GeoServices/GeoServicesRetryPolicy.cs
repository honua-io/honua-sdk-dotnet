// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Honua.Sdk.GeoServices;

// Retries idempotent HTTP methods, the idempotent /query POST fallback and posts with an
// idempotency key, honors Honua-Retryable: false on 503 responses, and retries HTTP 200
// GeoServices error envelopes carrying 429/503 or Honua-Retryable: true.
internal static class GeoServicesRetryPolicy
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static bool IsRetryableRequest(HttpRequestMessage? request)
    {
        if (request is null)
        {
            return true;
        }

        var method = request.Method;
        if (method == HttpMethod.Get
            || method == HttpMethod.Head
            || method == HttpMethod.Options
            || method == HttpMethod.Trace
            || method == HttpMethod.Put
            || method == HttpMethod.Delete)
        {
            return true;
        }

        return method == HttpMethod.Post && (HasIdempotencyKey(request) || IsQueryRequest(request));
    }

    public static async ValueTask<bool> ShouldRetryAsync(
        Outcome<HttpResponseMessage> outcome,
        HttpRequestMessage? request,
        CancellationToken cancellationToken = default)
    {
        if (!IsRetryableRequest(request))
        {
            return false;
        }

        if (outcome.Exception is not null)
        {
            return IsTransientOutcome(outcome);
        }

        if (outcome.Result is not { } response)
        {
            return false;
        }

        var headerRetryable = HonuaRestHttpClientRegistration.TryParseRetryableHeader(response);
        if (headerRetryable == false)
        {
            return false;
        }

        // The server answers 409 while the first request with the same key is still running.
        var waitsForFirstRequest = request is not null && HasIdempotencyKey(request);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return IsTransientOutcome(outcome) || (waitsForFirstRequest && response.StatusCode == HttpStatusCode.Conflict);
        }

        var envelope = await ReadErrorEnvelopeAsync(response, cancellationToken).ConfigureAwait(false);
        return envelope is not null &&
            (IsRetryable(envelope, headerRetryable == true) || (waitsForFirstRequest && envelope.Code == (int)HttpStatusCode.Conflict));
    }

    public static async ValueTask<TimeSpan?> TryGetRetryDelayAsync(
        HttpResponseMessage? response,
        CancellationToken cancellationToken = default)
    {
        if (response is null)
        {
            return null;
        }

        var headerDelay = TryGetRetryAfterHeader(response);
        if (headerDelay.HasValue)
        {
            return headerDelay.Value;
        }

        if (response.StatusCode != HttpStatusCode.OK || !HonuaGeoServicesEnvelopeInspector.IsJsonResponse(response))
        {
            return null;
        }

        var envelope = await HonuaGeoServicesEnvelopeInspector.TryInspectAsync(response, cancellationToken)
            .ConfigureAwait(false);
        return envelope?.RetryAfter;
    }

    private static bool IsTransientOutcome(Outcome<HttpResponseMessage> outcome)
        => HttpClientResiliencePredicates.IsTransient(outcome);

    private static bool HasIdempotencyKey(HttpRequestMessage request) => request.Headers.Contains(IdempotencyKeyHeader);

    private static async ValueTask<GeoServicesEnvelope?> ReadErrorEnvelopeAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var headerAllowsRetry = HonuaRestHttpClientRegistration.TryParseRetryableHeader(response) == true;
        return headerAllowsRetry || HonuaGeoServicesEnvelopeInspector.IsJsonResponse(response)
            ? await HonuaGeoServicesEnvelopeInspector.TryInspectAsync(response, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private static bool IsRetryable(GeoServicesEnvelope envelope, bool headerAllowsRetry)
        => envelope.Retryable ?? (headerAllowsRetry || envelope.Code is 429 or 503);

    private static TimeSpan? TryGetRetryAfterHeader(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta is TimeSpan delta)
        {
            return delta > TimeSpan.Zero ? delta : TimeSpan.Zero;
        }

        if (retryAfter.Date is DateTimeOffset date)
        {
            var remaining = date - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        return null;
    }

    private static bool IsQueryRequest(HttpRequestMessage request)
    {
        var uri = request.RequestUri;
        if (uri is null)
        {
            return false;
        }

        var path = uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString;
        var queryStart = path.IndexOf('?', StringComparison.Ordinal);
        if (queryStart >= 0)
        {
            path = path[..queryStart];
        }

        path = path.TrimEnd('/');
        return path.EndsWith("/query", StringComparison.OrdinalIgnoreCase);
    }
}
