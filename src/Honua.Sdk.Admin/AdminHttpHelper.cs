// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;

namespace Honua.Sdk.Admin;

internal static class AdminHttpHelper
{
    public static HonuaResponseReader Json { get; } =
        new(static (message, failure) => new HonuaAdminApiException(message, failure));

    public static HonuaResponseReader WriteJson { get; } = Json.AnswerToWrite();

    public static void EnsureSuccess(HttpResponseMessage response, string body, string fallbackMessage)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw CreateException(response, body, fallbackMessage);
        }
    }

    public static void EnsureGeoServicesSuccess(HttpResponseMessage response, string body, string fallbackMessage)
    {
        JsonElement? error = ReadRoot(body) is { } root && root.TryGetProperty("error", out var reported) ? reported : null;
        if (response.IsSuccessStatusCode && !(error is { } sent && ServerExplanation.IsError(sent)))
        {
            return;
        }

        var code = error is { ValueKind: JsonValueKind.Object } envelope
            && envelope.TryGetProperty("code", out var number)
            && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var parsed)
                ? parsed
                : (int?)null;
        throw new HonuaAdminApiException(
            Explain(response, body, fallbackMessage),
            HonuaHttpFailure.FromResponse(response, body, code));
    }

    public static void EnsureEnvelopeSucceeded(HttpResponseMessage response, string body)
    {
        if (ReadRoot(body) is { } root
            && root.TryGetProperty("success", out var success)
            && success.ValueKind == JsonValueKind.False)
        {
            throw CreateException(response, body, "API response indicated failure.");
        }
    }

    private static HonuaAdminApiException CreateException(HttpResponseMessage response, string body, string fallbackMessage) =>
        new(Explain(response, body, fallbackMessage), HonuaHttpFailure.FromResponse(response, body));

    private static string Explain(HttpResponseMessage response, string body, string fallbackMessage) => response.IsSuccessStatusCode
        ? ServerExplanation.In(body) ?? fallbackMessage
        : HttpProblemResponse.Explain(response, body, fallbackMessage);

    private static JsonElement? ReadRoot(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
