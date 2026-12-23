// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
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
            throw new HonuaPortalException(ex.Message, HonuaHttpFailure.FromException(ex));
        }

        EnsurePortalSuccess(response, body);
        return body;
    }

    internal static HonuaResponseReader Json { get; } =
        new(static (message, failure) => new HonuaPortalException(message, failure));

    internal static PortalTokenCredential ParseTokenCredential(string body)
    {
        var wire = Json.Read(body, PortalJsonContext.Default.GenerateTokenWireResponse, "Portal generateToken response");
        if (string.IsNullOrEmpty(wire.Token))
        {
            throw Json.Invalid("Portal generateToken response did not include a non-empty token.");
        }

        if (wire.Expires is null or < 0)
        {
            throw Json.Invalid("Portal generateToken response did not include a valid Unix-millisecond expires timestamp.");
        }

        return new PortalTokenCredential
        {
            Token = wire.Token,
            Expires = wire.Expires.Value,
            Ssl = wire.Ssl ?? true,
        };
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
        if (GeoServicesHttp.TryParseErrorEnvelope(body) is { } envelope)
        {
            throw new HonuaPortalException(
                envelope.Message,
                HonuaHttpFailure.FromResponse(response, body, envelope.ErrorCode))
            {
                PortalErrorCode = envelope.ErrorCode,
                Details = envelope.Details,
            };
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaPortalException(
                GeoServicesHttp.TryExtractErrorMessage(body) ?? HttpProblemResponse.ReasonOr(response, "Portal request failed."),
                HonuaHttpFailure.FromResponse(response, body));
        }
    }
}
