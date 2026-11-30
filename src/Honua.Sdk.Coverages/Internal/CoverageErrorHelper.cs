// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Coverages.Exceptions;

namespace Honua.Sdk.Coverages.Internal;

internal static class CoverageErrorHelper
{
    public static bool IsBudgetExceeded(HttpStatusCode statusCode)
        => statusCode == HttpStatusCode.RequestEntityTooLarge;

    public static HonuaRasterBudgetException CreateBudgetException(
        HttpResponseMessage response,
        string? body,
        string? fallbackMessage = null)
    {
        var fallback = fallbackMessage
            ?? (string.IsNullOrWhiteSpace(response.ReasonPhrase)
                ? "Raster coverage request exceeded the synchronous response budget."
                : response.ReasonPhrase);

        var message = HonuaProblemDetailsParser.ResolveMessage(body, fallback, out var problem);
        var payload = TryParseJsonPayload(body);

        return new HonuaRasterBudgetException(
            response.StatusCode,
            message,
            new HonuaRasterBudgetDetails
            {
                ResponseBody = body,
                ProblemType = problem?.Type,
                ProblemTitle = problem?.Title,
                ProblemDetail = problem?.Detail,
                Payload = payload,
            });
    }

    private static JsonElement? TryParseJsonPayload(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
