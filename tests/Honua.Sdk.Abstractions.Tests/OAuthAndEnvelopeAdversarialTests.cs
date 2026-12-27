// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class OAuthAndEnvelopeAdversarialTests
{
    [Theory]
    [InlineData("\"NaN\"")]
    [InlineData("\"Infinity\"")]
    [InlineData("\"-Infinity\"")]
    [InlineData("1e308")]
    [InlineData("-1e308")]
    [InlineData("999999999999999")]
    public void Parse_ExtremeOrNonFiniteExpiresIn_DoesNotThrowArgumentOutOfRange(string expiresInJson)
    {
        var now = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);
        using var doc = JsonDocument.Parse($$"""{"access_token":"tok","expires_in":{{expiresInJson}}}""");

        var parsed = HonuaOAuthTokenEndpointResponse.Parse(doc.RootElement, now);

        Assert.Equal("tok", parsed.AccessToken.Token);
    }

    [Fact]
    public void AccessToken_IsUsable_AtMinValueWithPositiveSkew_ReturnsFalseWithoutThrowing()
    {
        var token = new HonuaAccessToken
        {
            Token = "tok",
            ExpiresAtUtc = DateTimeOffset.MinValue,
        };

        Assert.False(token.IsUsable(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public async Task EnvelopeInspector_DisposesStreamWhenProbeReadThrows()
    {
        var stream = new ThrowingReadStream();
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(stream),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        await Assert.ThrowsAsync<IOException>(
            () => HonuaGeoServicesEnvelopeInspector.TryInspectAsync(response, CancellationToken.None).AsTask());
        Assert.True(stream.Disposed);
    }

    private sealed class ThrowingReadStream : Stream
    {
        public bool Disposed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("boom");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromException<int>(new IOException("boom"));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
