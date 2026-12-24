// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpProblemResponse
{
    private const string AddressTooLong =
        "The request address is too long for the server. If a filter or a list of IDs makes it long, shorten it, " +
        "or read the Layer over GeoServices REST, which sends a long filter in the request body.";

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

    public static void EnsureAnswer(HttpResponseMessage response, string body, string whatFailed)
    {
        EnsureSuccess(response, body, whatFailed);
        if (ErrorDocument.Find(response, body) is { } error)
        {
            throw new HonuaHttpException(Explain(response, body, whatFailed), HonuaHttpFailure.FromResponse(response, body, error.Status));
        }
    }

    public static bool ReportsFailure(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("success", out var success)
                && success.ValueKind == JsonValueKind.False;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string DescribeStatus(HttpResponseMessage response, string whatFailed)
    {
        var server = response.RequestMessage is { } request ? HttpTransport.Origin(request) : "The server";
        var answer = $"{whatFailed.TrimEnd('.')}: {server} answered HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd() + ".";
        return response.StatusCode == HttpStatusCode.RequestUriTooLong ? $"{answer} {AddressTooLong}" : answer;
    }
}
