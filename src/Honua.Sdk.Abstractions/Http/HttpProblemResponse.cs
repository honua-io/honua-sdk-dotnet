// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpProblemResponse
{
    private const string AddressTooLong =
        "The filter is too long for a request address, and this protocol cannot send it in the request body. " +
        "Shorten the filter, or read the Layer over GeoServices REST, which sends a long filter in the body.";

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
        var answer = $"{whatFailed.TrimEnd('.')}: {server} answered HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd() + ".";
        return response.StatusCode == HttpStatusCode.RequestUriTooLong ? $"{answer} {AddressTooLong}" : answer;
    }
}
