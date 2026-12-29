// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions.Auth;
using Xunit;

namespace Honua.Sdk.Abstractions.Tests.Auth;

public sealed class HonuaActorSessionClientTests
{
    [Theory]
    [InlineData("https://gis.example.com", "https://gis.example.com/api/v1/auth/session")]
    [InlineData("https://gis.example.com/", "https://gis.example.com/api/v1/auth/session")]
    [InlineData("https://gis.example.com/honua", "https://gis.example.com/honua/api/v1/auth/session")]
    [InlineData("https://gis.example.com/honua/", "https://gis.example.com/honua/api/v1/auth/session")]
    [InlineData("https://gis.example.com/env/field?ignored=1#frag", "https://gis.example.com/env/field/api/v1/auth/session")]
    public void ResolveSessionUri_PreservesDeploymentPathPrefix(string baseAddress, string expected)
    {
        var resolved = HonuaActorSessionClient.ResolveSessionUri(new Uri(baseAddress));
        Assert.Equal(expected, resolved.AbsoluteUri);
    }

    [Fact]
    public async Task GetSessionAsync_DirectOidcToken_ReturnsCanonicalAndPersonalActor()
    {
        Uri? capturedUri = null;
        AuthenticationHeaderValue? capturedAuth = null;
        using var handler = new DelegateHandler((req, _) =>
        {
            capturedUri = req.RequestUri;
            capturedAuth = req.Headers.Authorization;
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"actorId":"user:alice","personalActorId":"opaque-personal-42"}"""));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com/honua") };
        var client = new HonuaActorSessionClient(http);

        var session = await client.GetSessionAsync(new HonuaActorSessionRequest { AccessToken = "oidc-jwt-token" });

        Assert.Equal("https://gis.example.com/honua/api/v1/auth/session", capturedUri?.AbsoluteUri);
        Assert.Equal("Bearer", capturedAuth?.Scheme);
        Assert.Equal("oidc-jwt-token", capturedAuth?.Parameter);
        Assert.Equal("user:alice", session.ActorId);
        Assert.Equal("opaque-personal-42", session.PersonalActorId);
        Assert.True(session.HasPersonalActor);
    }

    [Fact]
    public async Task GetSessionAsync_ServiceOrApiKeyIdentity_KeepsPersonalActorNull()
    {
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"actorId":"apikey:svc-sync"}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com/deployments/east") };
        http.DefaultRequestHeaders.Add("X-API-Key", "test-api-key");
        var client = new HonuaActorSessionClient(http);

        var session = await client.GetSessionAsync();

        Assert.Equal("apikey:svc-sync", session.ActorId);
        Assert.Null(session.PersonalActorId);
        Assert.False(session.HasPersonalActor);
    }

    [Fact]
    public async Task TryGetSessionAsync_InsecureRemoteHttpWithBearer_ThrowsInvalidOperationException()
    {
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"actorId":"user:alice"}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://gis.example.com/honua") };
        var client = new HonuaActorSessionClient(http);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.TryGetSessionAsync(new HonuaActorSessionRequest { AccessToken = "secret-bearer" }));
    }

    [Fact]
    public async Task TryGetSessionAsync_LoopbackHttp_PermitsLocalDevelopment()
    {
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"actorId":"user:local","personalActorId":"p-1"}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8080/honua") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync(new HonuaActorSessionRequest { AccessToken = "local-token" });

        Assert.True(outcome.IsVerified);
        Assert.Equal("user:local", outcome.Session?.ActorId);
        Assert.Equal("p-1", outcome.Session?.PersonalActorId);
    }

    [Fact]
    public async Task TryGetSessionAsync_CallerCancellation_PropagatesOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var handler = new DelegateHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"actorId":"user:alice"}"""));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.TryGetSessionAsync(cancellationToken: cts.Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, HonuaActorSessionStatus.Unauthorized, HonuaFailureKind.Authentication)]
    [InlineData(HttpStatusCode.Forbidden, HonuaActorSessionStatus.Forbidden, HonuaFailureKind.Authorization)]
    [InlineData(HttpStatusCode.NotFound, HonuaActorSessionStatus.Unavailable, HonuaFailureKind.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HonuaActorSessionStatus.Unavailable, HonuaFailureKind.Unavailable)]
    public async Task TryGetSessionAsync_ErrorStatuses_ClassifyAndPopulateFailureReceipt(
        HttpStatusCode statusCode,
        HonuaActorSessionStatus expectedStatus,
        HonuaFailureKind expectedKind)
    {
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(JsonResponse(statusCode, """{"title":"Error","detail":"Rejected"}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(expectedStatus, outcome.Status);
        Assert.Equal((int)statusCode, outcome.HttpStatus);
        Assert.NotNull(outcome.FailureReceipt);
        Assert.Equal(expectedKind, outcome.FailureReceipt!.Kind);

        var ex = await Assert.ThrowsAsync<HonuaActorSessionApiException>(() => client.GetSessionAsync());
        Assert.Equal(expectedStatus, ex.Status);
        Assert.Equal((int)statusCode, ex.HttpStatus);
        Assert.Equal(expectedKind, ex.FailureKind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"actorId":"   "}""")]
    [InlineData("""{"actorId":123}""")]
    [InlineData("""{"actorId":"user:alice","personalActorId":42}""")]
    public async Task TryGetSessionAsync_MalformedBodies_ReturnMalformedResponse(string body)
    {
        using var handler = new DelegateHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, body)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.MalformedResponse, outcome.Status);
        Assert.Null(outcome.Session);
    }

    [Fact]
    public async Task TryGetSessionAsync_TransportFailure_ReturnsUnavailable()
    {
        using var handler = new DelegateHandler((_, _) => throw new HttpRequestException("Connection refused"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.Unavailable, outcome.Status);
    }

    [Fact]
    public async Task TryGetSessionAsync_TransportFailure_ReturnsUnavailableWithReceipt()
    {
        using var handler = new DelegateHandler((_, _) =>
            throw new HonuaHttpException(
                "Wrapped network error",
                new HonuaHttpFailure
                {
                    StatusCode = HttpStatusCode.ServiceUnavailable,
                    InnerException = new HttpRequestException("refused"),
                }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.Unavailable, outcome.Status);
        Assert.Equal(503, outcome.HttpStatus);
        Assert.NotNull(outcome.FailureReceipt);
        Assert.Equal(HonuaFailureKind.Unavailable, outcome.FailureReceipt!.Kind);
        Assert.True(outcome.FailureReceipt.Retryable);
    }

    [Fact]
    public async Task TryGetSessionAsync_DeclaredOversizedSuccessBody_ReturnsMalformedWithoutReadingStream()
    {
        long bytesRead = 0;
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(CreateTrackingResponse(
                HttpStatusCode.OK,
                HonuaActorSessionClient.MaxResponseBodyBytes + 1,
                count => bytesRead += count)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.MalformedResponse, outcome.Status);
        Assert.Equal(200, outcome.HttpStatus);
        Assert.Equal(0, bytesRead);
    }

    [Fact]
    public async Task TryGetSessionAsync_ChunkedOversizedSuccessBody_StopsAtLimitAndReturnsMalformed()
    {
        long bytesRead = 0;
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(CreateTrackingResponse(
                HttpStatusCode.OK,
                declaredLength: null,
                count => bytesRead += count)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.MalformedResponse, outcome.Status);
        Assert.Equal(HonuaActorSessionClient.MaxResponseBodyBytes + 1, bytesRead);
    }

    [Fact]
    public async Task TryGetSessionAsync_OversizedErrorBody_StillClassifiesHttpErrorWithoutUnboundedRead()
    {
        long bytesRead = 0;
        using var handler = new DelegateHandler((_, _) =>
            Task.FromResult(CreateTrackingResponse(
                HttpStatusCode.ServiceUnavailable,
                declaredLength: null,
                count => bytesRead += count)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.Unavailable, outcome.Status);
        Assert.Equal(503, outcome.HttpStatus);
        Assert.NotNull(outcome.FailureReceipt);
        Assert.Equal(HonuaFailureKind.Unavailable, outcome.FailureReceipt!.Kind);
        Assert.Equal(HonuaActorSessionClient.MaxResponseBodyBytes + 1, bytesRead);
    }

    [Fact]
    public async Task TryGetSessionAsync_Utf8BomPayloadWithinLimit_Succeeds()
    {
        var payload = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes("""{"actorId":"user:bom"}"""))
            .ToArray();
        using var handler = new DelegateHandler((_, _) => Task.FromResult(CreateUtf8BytesResponse(payload)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://gis.example.com") };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.True(outcome.IsVerified);
        Assert.Equal("user:bom", outcome.Session?.ActorId);
    }

    [Fact]
    public async Task TryGetSessionAsync_StalledBodyBelowLimit_HonorsHttpClientTimeoutAndReturnsUnavailable()
    {
        using var handler = new DelegateHandler((_, _) => Task.FromResult(CreateStalledBodyResponse()));
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://gis.example.com"),
            Timeout = TimeSpan.FromMilliseconds(150),
        };
        var client = new HonuaActorSessionClient(http);

        var outcome = await client.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.Unavailable, outcome.Status);
    }

    [Fact]
    public void SourceGeneratedContext_RoundTripsActorSession()
    {
        var session = new HonuaAuthenticatedActorSession
        {
            ActorId = "user:bob",
            PersonalActorId = "personal-99",
        };
        var json = JsonSerializer.Serialize(session, HonuaActorSessionJsonContext.Default.HonuaAuthenticatedActorSession);
        var roundTrip = JsonSerializer.Deserialize(json, HonuaActorSessionJsonContext.Default.HonuaAuthenticatedActorSession);

        Assert.Equal(session, roundTrip);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string body) =>
        new(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }

    private static HttpResponseMessage CreateStalledBodyResponse()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StalledReadStream()),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return response;
    }

    private sealed class StalledReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }

    private static HttpResponseMessage CreateUtf8BytesResponse(byte[] payload)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(payload),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        return response;
    }

    private static HttpResponseMessage CreateTrackingResponse(
        HttpStatusCode statusCode,
        long? declaredLength,
        Action<int> onBytesRead)
        => new(statusCode)
        {
            Content = new TrackingContent(declaredLength, HonuaActorSessionClient.MaxResponseBodyBytes * 8, onBytesRead),
        };

    private sealed class TrackingContent : HttpContent
    {
        private readonly long? _declaredLength;
        private readonly int _totalBytesToEmit;
        private readonly Action<int> _onBytesRead;

        public TrackingContent(long? declaredLength, int totalBytesToEmit, Action<int> onBytesRead)
        {
            _declaredLength = declaredLength;
            _totalBytesToEmit = totalBytesToEmit;
            _onBytesRead = onBytesRead;
            Headers.ContentType = new MediaTypeHeaderValue("application/json");
            if (declaredLength.HasValue)
            {
                Headers.ContentLength = declaredLength.Value;
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => throw new NotSupportedException();

        protected override Task<Stream> CreateContentReadStreamAsync()
            => Task.FromResult<Stream>(new RepeatingByteStream(_totalBytesToEmit, _onBytesRead));

        protected override bool TryComputeLength(out long length)
        {
            if (_declaredLength.HasValue)
            {
                length = _declaredLength.Value;
                return true;
            }

            length = 0;
            return false;
        }
    }

    private sealed class RepeatingByteStream(int remaining, Action<int> onBytesRead) : Stream
    {
        private int _remaining = remaining;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(Span<byte> buffer)
        {
            if (_remaining <= 0)
            {
                return 0;
            }

            var toWrite = Math.Min(buffer.Length, _remaining);
            buffer[..toWrite].Fill((byte)'x');
            _remaining -= toWrite;
            onBytesRead(toWrite);
            return toWrite;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Read(buffer.Span));
    }
}
