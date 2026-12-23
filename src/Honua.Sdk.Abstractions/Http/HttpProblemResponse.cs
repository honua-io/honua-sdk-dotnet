// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

/// <summary>Turns an unsuccessful response into the shared HTTP exception.</summary>
internal static class HttpProblemResponse
{
    public static string ReasonOr(HttpResponseMessage response, string fallbackMessage) =>
        string.IsNullOrWhiteSpace(response.ReasonPhrase) ? fallbackMessage : response.ReasonPhrase;

    public static string Explain(string? body, string fallbackMessage) =>
        HonuaProblemDetailsParser.ResolveMessage(body, fallbackMessage, out _);

    public static HonuaHttpException CreateException(HttpResponseMessage response, string? body, string fallbackMessage) =>
        new(Explain(body, ReasonOr(response, fallbackMessage)), HonuaHttpFailure.FromResponse(response, body));

    public static void EnsureSuccess(HttpResponseMessage response, string? body, string fallbackMessage)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw CreateException(response, body, fallbackMessage);
        }
    }
}
