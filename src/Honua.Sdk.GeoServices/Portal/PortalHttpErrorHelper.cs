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

internal sealed class PortalHttpTransport(HttpClient httpClient, HonuaPortalClientOptions options)
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly HonuaPortalClientOptions _options = options;

    internal async Task<string> SendAndReadBodyAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // When retries are disabled, HonuaAttemptResponseTimeoutHandler is absent and HttpClient.Timeout stops
        // once headers arrive under ResponseHeadersRead. Link a timeout budget across both send and body read.
        using var timeoutCts = CreateUnretriedTimeoutScope(cancellationToken);
        var effectiveToken = timeoutCts?.Token ?? cancellationToken;

        using var response = await _httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            effectiveToken).ConfigureAwait(false);

        string body;
        try
        {
            body = await GeoServicesHttp.ReadStringWithLimitAsync(
                response,
                _options.MaxResponseBytes,
                effectiveToken).ConfigureAwait(false);
        }
        catch (HonuaFeatureServerResponseTooLargeException ex)
        {
            throw new HonuaPortalException(ex.StatusCode, ex.Message, ex);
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
            throw new HonuaPortalException(HttpStatusCode.OK, "Failed to deserialize Portal generateToken response.", ex);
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
                ?? throw new HonuaPortalException(
                    HttpStatusCode.OK,
                    errorMessage,
                    new HonuaPortalErrorDetails { ResponseBody = body });
        }
        catch (JsonException ex)
        {
            throw new HonuaPortalException(HttpStatusCode.OK, errorMessage, ex);
        }
    }

    private CancellationTokenSource? CreateUnretriedTimeoutScope(CancellationToken cancellationToken)
    {
        if (_options.EnableRetry ||
            _options.Timeout <= TimeSpan.Zero ||
            _options.Timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(_options.Timeout);
        return linked;
    }

    private static void EnsurePortalSuccess(HttpResponseMessage response, string body)
    {
        var envelope = !string.IsNullOrWhiteSpace(body)
            ? GeoServicesHttp.TryParseErrorEnvelope(body, response)
            : null;

        if (response.IsSuccessStatusCode)
        {
            if (envelope is { } error)
            {
                throw CreateEnvelopeException(error.StatusCode, error, body);
            }

            return;
        }

        if (envelope is { } failedEnvelope)
        {
            throw CreateEnvelopeException(response.StatusCode, failedEnvelope, body);
        }

        var message = GeoServicesHttp.TryExtractErrorMessage(body)
            ?? response.ReasonPhrase
            ?? "Portal request failed.";
        throw new HonuaPortalException(
            response.StatusCode,
            message,
            new HonuaPortalErrorDetails
            {
                ResponseBody = body,
                FailureReceipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body),
                RetryAfter = GeoServicesHttp.TryGetRetryAfter(response),
            });
    }

    private static HonuaPortalException CreateEnvelopeException(
        HttpStatusCode statusCode,
        GeoServicesErrorEnvelope envelope,
        string body)
        => new(
            statusCode,
            envelope.Message,
            new HonuaPortalErrorDetails
            {
                PortalErrorCode = envelope.ErrorCode,
                Details = envelope.Details,
                ResponseBody = body,
                FailureReceipt = envelope.FailureReceipt,
                RetryAfter = envelope.RetryAfter,
            });
}
