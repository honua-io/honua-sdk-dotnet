// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Exceptions;
using Honua.Sdk.GeoServices.Portal.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.Portal;

public sealed class HonuaPortalClientTests
{
    internal const long SampleExpiresMs = 1_767_225_600_000L; // 2026-01-01T00:00:00Z in Unix ms

    internal static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode statusCode = HttpStatusCode.OK,
        TimeSpan? retryAfter = null)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (retryAfter is { } delta)
        {
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(delta);
        }

        return response;
    }

    [Fact]
    public async Task GenerateTokenAsync_PostsFormPreservesUnixMillisecondsAndStoresToken()
    {
        HttpMethod? capturedMethod = null;
        Uri? capturedUri = null;
        string? capturedBody = null;
        string? capturedAuth = null;

        using var handler = new MockHttpHandler(async req =>
        {
            capturedMethod = req.Method;
            capturedUri = req.RequestUri;
            capturedAuth = req.Headers.Authorization?.ToString();
            capturedBody = await req.Content!.ReadAsStringAsync();
            return JsonResponse($$"""{"token":"tok-123","expires":{{SampleExpiresMs}},"ssl":true}""");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);

        var credential = await client.GenerateTokenAsync(new PortalGenerateTokenRequest
        {
            Username = "alice",
            Password = "secret",
            ExpirationMinutes = 60,
        });

        Assert.Equal(HttpMethod.Post, capturedMethod);
        Assert.Equal(new Uri("https://honua.example/sharing/rest/generateToken"), capturedUri);
        Assert.Null(capturedAuth);
        Assert.NotNull(capturedBody);
        Assert.Contains("username=alice", capturedBody, StringComparison.Ordinal);
        Assert.Contains("password=secret", capturedBody, StringComparison.Ordinal);
        Assert.Contains("client=requestip", capturedBody, StringComparison.Ordinal);
        Assert.Contains("expiration=60", capturedBody, StringComparison.Ordinal);
        Assert.Contains("f=json", capturedBody, StringComparison.Ordinal);

        Assert.Equal("tok-123", credential.Token);
        Assert.Equal(SampleExpiresMs, credential.Expires);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(SampleExpiresMs), credential.ExpiresAt);
        Assert.True(credential.Ssl);
        Assert.Equal("tok-123", client.CurrentToken);
        Assert.Equal(credential, client.CurrentCredential);
        Assert.DoesNotContain("tok-123", credential.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_ThatStillWaitsForAToken_IsASignInFailure()
    {
        var origin = new Uri("https://honua.example");
        var options = new HonuaPortalClientOptions
        {
            BaseAddress = origin,
            BearerTokenProvider = _ => throw new HttpRequestException("The identity provider is down."),
        };
        using var http = new HttpClient(new HonuaPortalAuthHandler(options, origin, new MockHttpHandler(_ => throw new InvalidOperationException())))
        {
            BaseAddress = origin,
        };

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => new HonuaPortalClient(http).SearchAsync(new() { Query = "parks" }));

        Assert.Equal(("sign_in_failed", false), (failure.MachineCode, failure.WriteMayHaveCommitted));
    }

    [Fact]
    public async Task GenerateTokenAsync_UnreadableAnswer_IsNotKeptOnTheException()
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(JsonResponse("""{"token":"tok-123","expires":""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);

        var failure = await Assert.ThrowsAsync<HonuaPortalException>(() =>
            client.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "alice", Password = "secret" }));

        Assert.Null(failure.ResponseBody);
        Assert.Null(failure.InnerException);
        Assert.Equal("The Portal generateToken response is not readable.", failure.Message);
    }

    [Fact]
    public async Task GenerateTokenAsync_RefererBinding_UsesExplicitOrDefaultOriginReferer()
    {
        var bodies = new List<string>();
        using var handler = new MockHttpHandler(async req =>
        {
            bodies.Add(await req.Content!.ReadAsStringAsync());
            return JsonResponse($$"""{"token":"tok-ref","expires":{{SampleExpiresMs}},"ssl":true}""");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://portal.example/gis/sharing/rest") };
        var client = new HonuaPortalClient(http);

        await client.GenerateTokenAsync(new PortalGenerateTokenRequest
        {
            Username = "alice",
            Password = "secret",
            Client = "referer",
        });

        await client.GenerateTokenAsync(new PortalGenerateTokenRequest
        {
            Username = "alice",
            Password = "secret",
            Referer = "https://app.example",
        });

        Assert.Equal(2, bodies.Count);
        Assert.Contains("client=referer", bodies[0], StringComparison.Ordinal);
        Assert.Contains("referer=https%3A%2F%2Fportal.example", bodies[0], StringComparison.Ordinal);
        Assert.Contains("client=referer", bodies[1], StringComparison.Ordinal);
        Assert.Contains("referer=https%3A%2F%2Fapp.example", bodies[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task GenerateTokenAsync_ValidatesArgumentsAndResponseContract()
    {
        using var emptyTokenHandler = new MockHttpHandler(_ => Task.FromResult(JsonResponse("""{"token":"","expires":1767225600000}""")));
        using var emptyTokenHttp = new HttpClient(emptyTokenHandler) { BaseAddress = new Uri("https://honua.example") };
        var emptyTokenClient = new HonuaPortalClient(emptyTokenHttp);

        await Assert.ThrowsAsync<ArgumentNullException>(() => emptyTokenClient.GenerateTokenAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => emptyTokenClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = " ", Password = "pw" }));
        await Assert.ThrowsAsync<ArgumentException>(() => emptyTokenClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "u", Password = "" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => emptyTokenClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "u", Password = "pw", ExpirationMinutes = 0 }));
        await Assert.ThrowsAsync<HonuaPortalException>(() => emptyTokenClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "u", Password = "pw" }));

        using var missingExpiresHandler = new MockHttpHandler(_ => Task.FromResult(JsonResponse("""{"token":"tok"}""")));
        using var missingExpiresHttp = new HttpClient(missingExpiresHandler) { BaseAddress = new Uri("https://honua.example") };
        var missingExpiresClient = new HonuaPortalClient(missingExpiresHttp);
        await Assert.ThrowsAsync<HonuaPortalException>(() => missingExpiresClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "u", Password = "pw" }));
    }

    [Fact]
    public async Task GenerateTokenAsync_RefusesRemotePlainHttpAndAllowsLoopbackHttp()
    {
        var remoteCalled = false;
        using var remoteHandler = new MockHttpHandler(_ =>
        {
            remoteCalled = true;
            return Task.FromResult(JsonResponse($$"""{"token":"t","expires":{{SampleExpiresMs}}}"""));
        });
        using var remoteHttp = new HttpClient(remoteHandler) { BaseAddress = new Uri("http://portal.example.com") };
        var remoteClient = new HonuaPortalClient(remoteHttp);

        await Assert.ThrowsAsync<InvalidOperationException>(() => remoteClient.GenerateTokenAsync(
            new PortalGenerateTokenRequest { Username = "alice", Password = "secret" }));
        Assert.False(remoteCalled);

        using var localHandler = new MockHttpHandler(_ => Task.FromResult(JsonResponse($$"""{"token":"local-tok","expires":{{SampleExpiresMs}}}""")));
        using var localHttp = new HttpClient(localHandler) { BaseAddress = new Uri("http://127.0.0.1:8080") };
        var localClient = new HonuaPortalClient(localHttp);

        var cred = await localClient.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "alice", Password = "secret" });
        Assert.Equal("local-tok", cred.Token);
    }

    [Fact]
    public async Task GetInfoAsync_NormalizesSharingRestBaseAndOmitsToken()
    {
        Uri? capturedUri = null;
        string? capturedAuth = null;

        using var handler = new MockHttpHandler(req =>
        {
            capturedUri = req.RequestUri;
            capturedAuth = req.Headers.Authorization?.ToString();
            return Task.FromResult(JsonResponse("""
                {
                  "owningSystemUrl": "https://honua.example/gis",
                  "authInfo": {
                    "isTokenBasedSecurity": true,
                    "tokenServicesUrl": "https://honua.example/gis/sharing/rest/generateToken"
                  }
                }
                """));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example/gis/sharing/rest/") };
        var client = new HonuaPortalClient(http);
        client.SetToken("held-token");

        var info = await client.GetInfoAsync();

        Assert.Equal(new Uri("https://honua.example/gis/sharing/rest/info?f=json"), capturedUri);
        Assert.Null(capturedAuth);
        Assert.Equal("https://honua.example/gis", info.OwningSystemUrl);
        Assert.NotNull(info.AuthInfo);
        Assert.True(info.AuthInfo.IsTokenBasedSecurity);
        Assert.Equal("https://honua.example/gis/sharing/rest/generateToken", info.AuthInfo.TokenServicesUrl);
    }

    [Fact]
    public async Task GetPortalSelfAsync_SupportsAnonymousHeldTokenAndOverrideToken()
    {
        var capturedAuths = new List<string?>();
        using var handler = new MockHttpHandler(req =>
        {
            capturedAuths.Add(req.Headers.Authorization?.ToString());
            var userJson = req.Headers.Authorization is null
                ? "null"
                : """{"username":"alice","fullName":"Alice Example","role":"org_user"}""";
            return Task.FromResult(JsonResponse($$"""
                {
                  "id": "0123456789ABCDEF",
                  "isPortal": true,
                  "name": "Honua",
                  "portalName": "Honua",
                  "user": {{userJson}},
                  "helperServices": {
                    "route": { "url": "https://honua.example/rest/services/Routing/NAServer/Route" }
                  }
                }
                """));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);

        var anon = await client.GetPortalSelfAsync();
        Assert.True(anon.IsPortal);
        Assert.Null(anon.User);
        Assert.Equal("https://honua.example/rest/services/Routing/NAServer/Route", anon.HelperServices?.Route?.Url);

        client.SetToken("held-token");
        var authed = await client.GetPortalSelfAsync();
        Assert.NotNull(authed.User);
        Assert.Equal("alice", authed.User.Username);
        Assert.Equal("Alice Example", authed.User.FullName);
        Assert.Equal("org_user", authed.User.Role);

        _ = await client.GetPortalSelfAsync(token: "override-token");

        client.SetToken(null);
        Assert.Null(client.CurrentToken);
        Assert.Null(client.CurrentCredential);

        Assert.Equal([null, "Bearer held-token", "Bearer override-token"], capturedAuths);
    }

    [Fact]
    public async Task Requests_HonorCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var handler = new MockHttpHandler(_ => throw new InvalidOperationException("Should not execute when cancelled."));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetInfoAsync(cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GenerateTokenAsync(
            new PortalGenerateTokenRequest { Username = "u", Password = "p" },
            cts.Token));
    }

    [Fact]
    public async Task DirectlyConstructedClient_AppliesFallbackCredentialsToSharingReadsOnly()
    {
        var seenApiKeys = new List<(string Path, string? ApiKey)>();
        using var handler = new MockHttpHandler(req =>
        {
            var apiKey = req.Headers.TryGetValues("X-API-Key", out var values) ? values.FirstOrDefault() : null;
            seenApiKeys.Add((req.RequestUri!.AbsolutePath, apiKey));
            var body = req.RequestUri.AbsolutePath.EndsWith("/generateToken", StringComparison.Ordinal)
                ? $$"""{"token":"issued-tok","expires":{{SampleExpiresMs}},"ssl":true}"""
                : req.RequestUri.AbsolutePath.EndsWith("/search", StringComparison.Ordinal)
                    ? """{"query":"","total":0,"start":0,"num":0,"nextStart":-1,"results":[]}"""
                    : """{"owningSystemUrl":"https://honua.example","isPortal":true}""";
            return Task.FromResult(JsonResponse(body));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example"),
            ApiKey = "direct-api-key",
        });

        _ = await client.GetInfoAsync();
        _ = await client.GetPortalSelfAsync();
        _ = await client.SearchAsync();
        _ = await client.GenerateTokenAsync(new PortalGenerateTokenRequest { Username = "alice", Password = "secret" });

        Assert.Equal(
            [
                ("/sharing/rest/info", null),
                ("/sharing/rest/portals/self", "direct-api-key"),
                ("/sharing/rest/search", "direct-api-key"),
                ("/sharing/rest/generateToken", null),
            ],
            seenApiKeys);
    }

    [Fact]
    public async Task DisableRetry_BoundsStalledResponseBodyReadByTimeout()
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StalledBodyHttpContent(),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example") };
        var client = new HonuaPortalClient(http, new HonuaPortalClientOptions
        {
            BaseAddress = new Uri("https://honua.example"),
            EnableRetry = false,
            Timeout = TimeSpan.FromMilliseconds(50),
        });

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.GetInfoAsync());
        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("client option Timeout (50 ms)", failure.Message, StringComparison.Ordinal);
    }

    private sealed class StalledBodyHttpContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => Task.CompletedTask;

        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
            => Task.FromResult<Stream>(new NeverCompletingReadStream());

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }

    private sealed class NeverCompletingReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}
