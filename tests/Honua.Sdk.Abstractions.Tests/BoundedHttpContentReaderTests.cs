// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class BoundedHttpContentReaderTests
{
    [Fact]
    public async Task ReadResponseStringAsync_ReturnsBodyWithinLimit()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"status":"ok"}""", Encoding.UTF8, "application/json"),
        };

        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, CancellationToken.None, maxBytes: 1024);

        Assert.Equal("""{"status":"ok"}""", body);
    }

    [Fact]
    public async Task ReadResponseStringAsync_ThrowsHonuaTransportExceptionWhenSuccessBodyExceedsLimit()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(new string('a', 256), Encoding.UTF8, "text/plain"),
        };

        var ex = await Assert.ThrowsAsync<HonuaTransportException>(() =>
            BoundedHttpContentReader.ReadResponseStringAsync(response, CancellationToken.None, maxBytes: 64));

        Assert.Contains("64 bytes", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadResponseStringAsync_RejectsDeclaredContentLengthWithoutReadingStream()
    {
        using var content = new DeclaredOversizedContent(BoundedHttpContentReader.DefaultMaxResponseBytes + 1);
        using var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = content };

        await Assert.ThrowsAsync<HonuaTransportException>(() =>
            BoundedHttpContentReader.ReadResponseStringAsync(response, CancellationToken.None));

        Assert.False(content.StreamAccessed);
    }

    [Fact]
    public async Task ReadResponseStringAsync_TruncatesOversizedErrorBodyWithoutThrowing()
    {
        var oversizedError = new string('e', BoundedHttpContentReader.DefaultMaxErrorBytes + 1024);
        using var response = new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent(oversizedError, Encoding.UTF8, "text/plain"),
        };

        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, CancellationToken.None);

        Assert.Equal(BoundedHttpContentReader.DefaultMaxErrorBytes, Encoding.UTF8.GetByteCount(body));
    }

    [Fact]
    public async Task ReadResponseStringAsync_DetectsUtf16BomWhenCharsetAbsent()
    {
        const string xml = "<WFS_Capabilities version=\"2.0.0\" />";
        var preamble = Encoding.Unicode.GetPreamble();
        var encoded = Encoding.Unicode.GetBytes(xml);
        var bytes = new byte[preamble.Length + encoded.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(encoded, 0, bytes, preamble.Length, encoded.Length);

        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes),
        };
        response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/xml");

        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, CancellationToken.None);

        Assert.Equal(xml, body);
    }

    private sealed class DeclaredOversizedContent(long declaredLength) : HttpContent
    {
        public bool StreamAccessed { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            StreamAccessed = true;
            return Task.CompletedTask;
        }

        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
        {
            StreamAccessed = true;
            return Task.FromResult(Stream.Null);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = declaredLength;
            return true;
        }
    }
}
