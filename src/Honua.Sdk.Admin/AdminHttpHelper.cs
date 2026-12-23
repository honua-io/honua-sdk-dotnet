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
            throw CreateException(response, body, TryExtractErrorMessage(body), fallbackMessage);
        }
    }

    public static void EnsureGeoServicesSuccess(HttpResponseMessage response, string body, string fallbackMessage)
    {
        var error = ReadObject(body, "error");
        if (error is null && response.IsSuccessStatusCode)
        {
            return;
        }

        var code = error is { } envelope
            && envelope.TryGetProperty("code", out var number)
            && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var parsed)
                ? parsed
                : (int?)null;
        var message = (error is { } reported ? TryGetString(reported, "message") : null)
            ?? TryExtractErrorMessage(body)
            ?? (response.IsSuccessStatusCode ? fallbackMessage : HttpProblemResponse.ReasonOr(response, fallbackMessage));
        throw new HonuaAdminApiException(message, HonuaHttpFailure.FromResponse(response, body, code));
    }

    public static void EnsureEnvelopeSucceeded(HttpResponseMessage response, string body)
    {
        if (ReadRoot(body) is { } root
            && root.TryGetProperty("success", out var success)
            && success.ValueKind == JsonValueKind.False)
        {
            throw CreateException(response, body, TryExtractErrorMessage(body), "API response indicated failure.");
        }
    }

    public static string? TryExtractErrorMessage(string body)
    {
        if (ReadRoot(body) is not { } root)
        {
            return null;
        }

        return TryGetString(root, "message")
            ?? (ReadObject(body, "error") is { } error ? TryGetString(error, "message") : null)
            ?? (HonuaProblemDetailsParser.TryParse(body, out var problem) ? problem?.Detail ?? problem?.Title : null);
    }

    private static HonuaAdminApiException CreateException(
        HttpResponseMessage response, string body, string? reported, string fallbackMessage)
        => new(
            reported ?? (response.IsSuccessStatusCode ? fallbackMessage : HttpProblemResponse.ReasonOr(response, fallbackMessage)),
            HonuaHttpFailure.FromResponse(response, body));

    private static JsonElement? ReadObject(string body, string propertyName)
        => ReadRoot(body) is { } root
            && root.TryGetProperty(propertyName, out var value)
            && value.ValueKind == JsonValueKind.Object
                ? value
                : null;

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

    private static string? TryGetString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
