// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Http;

internal sealed class HonuaRestTransport(HttpClient http, Action<HttpResponseMessage, string> ensureSuccess)
{
    public async Task<string> GetStringAsync(string endpoint, CancellationToken cancellationToken) =>
        (await GetDocumentAsync(new Uri(endpoint, UriKind.Relative), cancellationToken).ConfigureAwait(false)).Body;

    public async Task<RestDocument> GetDocumentAsync(Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        return await SendForDocumentAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RestDocument> SendForDocumentAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        return new RestDocument(
            await ReadStringAsync(response, cancellationToken).ConfigureAwait(false),
            response.RequestMessage?.RequestUri ?? request.RequestUri!);
    }

    public async Task<string> ReadStringAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        ensureSuccess(response, body);
        return body;
    }

    public Task<HttpResponseMessage> GetAsync(string endpoint, CancellationToken cancellationToken) =>
        http.GetOrFailAsync(new Uri(endpoint, UriKind.Relative), cancellationToken);

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        http.SendOrFailAsync(request, cancellationToken);

    public async Task<HttpResponseMessage> OpenAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        try
        {
            if (!response.IsSuccessStatusCode)
            {
                _ = await ReadStringAsync(response, cancellationToken).ConfigureAwait(false);
            }

            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    public Uri AddressOf(string endpoint) => RequestAddress.Below(http.BaseAddress, new Uri(endpoint, UriKind.Relative));

    public Uri FollowLink(Uri page, string link) => RequestAddress.LinkedFrom(page, link, http.BaseAddress);
}

internal readonly record struct RestDocument(string Body, Uri Address);
