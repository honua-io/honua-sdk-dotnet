// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal static class HttpTransport
{
    public static async Task<HttpResponseMessage> GetOrFailAsync(this HttpClient http, Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        return await http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<HttpResponseMessage> PostOrFailAsync(
        this HttpClient http, Uri address, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = content };
        return await http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<HttpResponseMessage> DeleteOrFailAsync(this HttpClient http, Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, address);
        return await http.SendOrFailAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public static Task<HttpResponseMessage> SendOrFailAsync(
        this HttpClient http, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.RequestUri = request.RequestUri is { } address ? RequestAddress.Below(http.BaseAddress, address) : http.BaseAddress;
        var timeouts = new RequestTimeouts(http.Timeout, SilenceSetting: "HttpClient.Timeout");
        return http.SendWithinAsync(request, new RequestLimits(request, timeouts), cancellationToken);
    }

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
