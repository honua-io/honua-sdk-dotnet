// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal readonly record struct OwsReport(string? Code, string? Text, string? Locator = null);

internal static class OwsFailures
{
    public static HonuaResponseReader Reader { get; } =
        new(static (message, failure) => new HonuaOwsException(message, failure));

    public static HonuaOwsException Reported(HttpResponseMessage response, string body, OwsReport report) => new(
        report.Text ?? $"OGC exception: {report.Code}",
        HonuaHttpFailure.FromOwsResponse(response, body, report.Code))
    {
        ExceptionCode = report.Code,
        Locator = report.Locator,
    };

    public static void EnsureSuccess(HttpResponseMessage response, string body, string service)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new HonuaOwsException(
                HttpProblemResponse.Explain(body, $"{service} request failed with HTTP {(int)response.StatusCode}."),
                HonuaHttpFailure.FromResponse(response, body));
        }
    }

    public static HonuaOwsException TooLarge(HttpResponseMessage response, string message) =>
        new(message, HonuaHttpFailure.ResponseTooLarge(response));
}
