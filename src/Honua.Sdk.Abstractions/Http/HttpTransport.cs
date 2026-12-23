// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpTransport
{
    // For clients that an application builds on its own HttpClient, without the registered request pipeline.
    public static async Task<HttpResponseMessage> SendOrFailAsync(
        this HttpClient http, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.RequestMessage ??= request;
            return response;
        }
        catch (HttpRequestException ex)
        {
            throw ConnectionFailed(ex, request);
        }
    }

    public static HonuaHttpException ConnectionFailed(Exception exception, HttpRequestMessage request) => new(
        $"The request to {Origin(request)} failed: {exception.Message}",
        HonuaHttpFailure.FromTransport(exception, request));

    public static string Origin(HttpRequestMessage request) =>
        request.RequestUri is { IsAbsoluteUri: true } uri ? uri.GetLeftPart(UriPartial.Authority) : "the server";
}
