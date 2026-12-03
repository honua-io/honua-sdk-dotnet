// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions.Http;

internal readonly record struct HttpProblemFailure(
    HttpStatusCode StatusCode,
    string Message,
    string Body,
    HonuaProblemDetails? Problem,
    HonuaFailureReceipt Receipt);

internal static class HttpProblemResponse
{
    public static string ReasonOr(HttpResponseMessage response, string fallbackMessage) =>
        string.IsNullOrWhiteSpace(response.ReasonPhrase) ? fallbackMessage : response.ReasonPhrase;

    public static HttpProblemFailure Describe(HttpResponseMessage response, string body, string fallbackMessage)
    {
        var message = HonuaProblemDetailsParser.ResolveMessage(body, fallbackMessage, out var problem);
        return new HttpProblemFailure(
            response.StatusCode,
            message,
            body,
            problem,
            HonuaFailureReceiptFactory.FromHttpResponse(response, body));
    }
}
