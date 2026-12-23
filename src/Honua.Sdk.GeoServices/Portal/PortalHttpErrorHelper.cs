// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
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

        using var response = await _httpClient
            .SendWithinAsync(request, new RequestLimits(request, RequestTimeouts.Of(_options)), cancellationToken)
            .ConfigureAwait(false);

        string body;
        try
        {
            body = await GeoServicesHttp.ReadStringWithLimitAsync(
                response,
                _options.MaxResponseBytes,
                cancellationToken).ConfigureAwait(false);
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
        var wire = ReadTokenResponse(body);
        if (string.IsNullOrEmpty(wire?.Token))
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

    // The body and the parser's message can repeat a token, so neither leaves this method.
    private static GenerateTokenWireResponse? ReadTokenResponse(string body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, PortalJsonContext.Default.GenerateTokenWireResponse);
        }
        catch (JsonException)
        {
            throw Json.Invalid("The Portal generateToken response is not readable.");
        }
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
                HttpProblemResponse.Explain(response, body, "Portal request failed."),
                HonuaHttpFailure.FromResponse(response, body));
        }
    }
}
