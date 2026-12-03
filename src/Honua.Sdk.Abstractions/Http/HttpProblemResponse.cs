// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions.Http;

internal readonly record struct HttpProblemFailure
{
    public required HttpStatusCode StatusCode { get; init; }

    public required string Message { get; init; }

    public required string Body { get; init; }

    public HonuaProblemDetails? Problem { get; init; }

    public required HonuaFailureReceipt Receipt { get; init; }
}

internal static class HttpProblemResponse
{
    public static string ReasonOr(HttpResponseMessage response, string fallbackMessage) =>
        string.IsNullOrWhiteSpace(response.ReasonPhrase) ? fallbackMessage : response.ReasonPhrase;

    public static HttpProblemFailure Describe(HttpResponseMessage response, string body, string fallbackMessage)
    {
        var message = HonuaProblemDetailsParser.ResolveMessage(body, fallbackMessage, out var problem);
        return new HttpProblemFailure
        {
            StatusCode = response.StatusCode,
            Message = message,
            Body = body,
            Problem = problem,
            Receipt = HonuaFailureReceiptFactory.FromHttpResponse(response, body),
        };
    }
}
