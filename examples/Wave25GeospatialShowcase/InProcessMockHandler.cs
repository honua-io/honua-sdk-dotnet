// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Wave25GeospatialShowcase;

internal sealed class InProcessMockHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(responder(request));

    public static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> responder)
        => new(new InProcessMockHandler(responder)) { BaseAddress = new Uri("https://honua.example") };

    public static HttpResponseMessage Json(string payload, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Xml(string payload)
        => new(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/xml") };

    public static HttpResponseMessage Binary(byte[] bytes, string mediaType)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return response;
    }

    public static byte[] GzipCompress(byte[] input)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(input, 0, input.Length);
        }

        return output.ToArray();
    }
}
