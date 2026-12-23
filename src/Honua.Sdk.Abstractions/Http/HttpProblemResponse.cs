// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpProblemResponse
{
    public static string Explain(HttpResponseMessage response, string? body, string whatFailed) =>
        ServerExplanation.In(body) ?? DescribeStatus(response, whatFailed);

    public static HonuaHttpException CreateException(HttpResponseMessage response, string? body, string whatFailed) =>
        new(Explain(response, body, whatFailed), HonuaHttpFailure.FromResponse(response, body));

    public static void EnsureSuccess(HttpResponseMessage response, string? body, string whatFailed)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw CreateException(response, body, whatFailed);
        }
    }

    private static string DescribeStatus(HttpResponseMessage response, string whatFailed)
    {
        var server = response.RequestMessage is { } request ? HttpTransport.Origin(request) : "The server";
        return $"{whatFailed.TrimEnd('.')}: {server} answered HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd() + ".";
    }
}
