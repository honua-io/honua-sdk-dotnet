// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpTransport
{
    // For clients that an application builds on its own HttpClient, without the registered request pipeline.
    public static Task<HttpResponseMessage> SendOrFailAsync(
        this HttpClient http, HttpRequestMessage request, CancellationToken cancellationToken) =>
        http.SendWithinAsync(request, new RequestLimits(request, new RequestTimeouts(http.Timeout, SilenceSetting: "HttpClient.Timeout")), cancellationToken);

    public static Task<HttpResponseMessage> SendWithinAsync(
        this HttpClient http, HttpRequestMessage request, RequestLimits limits, CancellationToken cancellationToken) =>
        limits.SendAsync(
            token => http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token), cancellationToken);

    public static HonuaHttpException ConnectionFailed(Exception exception, HttpRequestMessage request) => new(
        $"The request to {Origin(request)} failed: {exception.Message}",
        HonuaHttpFailure.FromTransport(exception, request));

    public static string Origin(HttpRequestMessage request) =>
        request.RequestUri is { IsAbsoluteUri: true } uri ? WithoutCredentials(uri, UriComponents.SchemeAndServer) : "the server";

    public static string WithoutCredentials(Uri uri, UriComponents parts) => uri.GetComponents(parts, UriFormat.UriEscaped);
}
