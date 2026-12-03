// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class FeatureServerColumnarStreamTests
{
    private static readonly byte[] ParquetPayload = "PAR1\x01\x02PAR1"u8.ToArray();
    private static readonly byte[] ArrowPayload = [0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00];

    [Theory]
    [InlineData(FeatureServerFormat.Parquet, "f=parquet", "application/vnd.apache.parquet")]
    [InlineData(FeatureServerFormat.Arrow, "f=arrow", "application/vnd.apache.arrow.stream")]
    public async Task QueryStreamAsync_NegotiatesFormatAndAcceptHeader_AndStreamsBytes(
        FeatureServerFormat format,
        string expectedQueryToken,
        string expectedMediaType)
    {
        var payload = format == FeatureServerFormat.Parquet ? ParquetPayload : ArrowPayload;
        Uri? capturedUri = null;
        string? capturedAccept = null;

        var handler = new StubHandler(request =>
        {
            capturedUri = request.RequestUri;
            capturedAccept = request.Headers.Accept.ToString();
            var content = new ByteArrayContent(payload);
            content.Headers.ContentType = new MediaTypeHeaderValue(expectedMediaType);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaFeatureServerClient(http);

        await using var stream = await client.QueryStreamAsync("parcels", 0, new FeatureServerQueryParams { Format = format });
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);

        Assert.Equal(payload, copy.ToArray());
        Assert.NotNull(capturedUri);
        Assert.Contains(expectedQueryToken, capturedUri!.Query, StringComparison.Ordinal);
        Assert.Contains(expectedMediaType, capturedAccept, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryStreamAsync_ThrowsFeatureServerException_OnInBandGeoServicesJsonError()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"error":{"code":400,"message":"Invalid where clause"}}""", Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaFeatureServerClient(http);

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(
            () => client.QueryStreamAsync("parcels", 0, new FeatureServerQueryParams { Format = FeatureServerFormat.Arrow }));

        Assert.Contains("Invalid where clause", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryStreamAsync_ThrowsFeatureServerException_OnUnexpectedContentType()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html>proxy error</html>", Encoding.UTF8, "text/html")
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaFeatureServerClient(http);

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(
            () => client.QueryStreamAsync("parcels", 0, new FeatureServerQueryParams { Format = FeatureServerFormat.Arrow }));

        Assert.Contains("Apache Arrow", ex.Message, StringComparison.Ordinal);
        Assert.Contains("text/html", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryStreamAsync_ThrowsFeatureServerExceptionWithDiagnosticSnippet_OnJson200WithoutErrorEnvelope()
    {
        const string payload = """{"features":[],"exceededTransferLimit":false}""";
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new OneShotJsonContent(payload),
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaFeatureServerClient(http);

        var ex = await Assert.ThrowsAsync<HonuaFeatureServerException>(
            () => client.QueryStreamAsync("parcels", 0, new FeatureServerQueryParams { Format = FeatureServerFormat.Arrow }));

        Assert.Contains("Apache Arrow", ex.Message, StringComparison.Ordinal);
        Assert.Contains("application/json", ex.Message, StringComparison.Ordinal);
        Assert.Equal(payload, ex.ResponseBody);
    }

    private sealed class OneShotJsonContent : HttpContent
    {
        private readonly byte[] _bytes;
        private bool _consumed;

        public OneShotJsonContent(string json)
        {
            _bytes = Encoding.UTF8.GetBytes(json);
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(_bytes).AsTask();

        protected override Stream CreateContentReadStream(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(_consumed, this);
            _consumed = true;
            return new MemoryStream(_bytes, writable: false);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = _bytes.Length;
            return true;
        }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
