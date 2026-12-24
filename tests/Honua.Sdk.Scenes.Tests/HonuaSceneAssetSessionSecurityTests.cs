// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class HonuaSceneAssetSessionSecurityTests
{
    [Theory]
    [InlineData("https://user:pass@maps.example.test/scenes/protected-campus/tileset.json")]
    [InlineData("https://user@maps.example.test/scenes/protected-campus/tileset.json")]
    [InlineData("https://evil.example.test/scenes/protected-campus/tileset.json")]
    [InlineData("https://sub.maps.example.test/scenes/protected-campus/tileset.json")]
    [InlineData("https://maps.example.test:8443/scenes/protected-campus/tileset.json")]
    [InlineData("http://maps.example.test/scenes/protected-campus/tileset.json")]
    [InlineData("http://maps.example.test:443/scenes/protected-campus/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus-evil/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus2/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus")]
    [InlineData("https://maps.example.test/scenes/other-scene/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus/../other-scene/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus/%2e%2e/other-scene/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus/%2fother/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus/%5cother/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus/%252e%252e/other/tileset.json")]
    public async Task FetchAssetAsync_OutOfScopeTargets_DeniedWithoutSendingRequestOrCredentials(string badTarget)
    {
        var requestsSent = 0;
        var assetHandler = new RecordingHandler((_, _) =>
        {
            requestsSent++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var session = await OpenProtectedSessionAsync(assetHandler);
        var badUri = new Uri(badTarget, UriKind.Absolute);

        Assert.False(session.IsUriInScope(badUri));
        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync(badUri));
        Assert.Equal(0, requestsSent);
        Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://cdn.other.test/tiles/0.b3dm")]
    [InlineData("//evil.example.test/scenes/protected-campus/0.b3dm")]
    [InlineData("../other-scene/tileset.json")]
    [InlineData("http://maps.example.test/scenes/protected-campus/tiles/0.b3dm")]
    [InlineData("https://user:pass@maps.example.test/scenes/protected-campus/tiles/0.b3dm")]
    public async Task FetchAssetAsync_HostileNestedAssetReferences_DeniedWithoutSendingCredentials(string nestedReference)
    {
        var requestsSent = 0;
        var assetHandler = new RecordingHandler((_, _) =>
        {
            requestsSent++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var session = await OpenProtectedSessionAsync(assetHandler);

        await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync(nestedReference));
        Assert.Equal(0, requestsSent);
    }

    [Fact]
    public async Task FetchAssetAsync_DisallowedHttpMethod_DeniedWithoutSendingCredentials()
    {
        var requestsSent = 0;
        var assetHandler = new RecordingHandler((_, _) =>
        {
            requestsSent++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var session = await OpenProtectedSessionAsync(assetHandler);
        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync(
            new Uri("https://maps.example.test/scenes/protected-campus/tileset.json"),
            HttpMethod.Post));

        Assert.Equal(0, requestsSent);
        Assert.Contains("POST", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redirect_ToInScopeTarget_StripsRevalidatesAndReattachesCredentialOnlyAfterScopeValidation()
    {
        var seenHops = new List<(Uri? Uri, HttpMethod Method, string? SceneToken, string? Authorization)>();
        var assetHandler = new RecordingHandler((request, _) =>
        {
            request.Headers.TryGetValues("X-Honua-Token", out var tokens);
            seenHops.Add((request.RequestUri, request.Method, tokens?.FirstOrDefault(), request.Headers.Authorization?.ToString()));

            if (request.RequestUri!.AbsolutePath == "/scenes/protected-campus/tileset.json")
            {
                return Task.FromResult(RedirectResponse(
                    HttpStatusCode.TemporaryRedirect,
                    new Uri("/scenes/protected-campus/v2/tileset.json", UriKind.Relative)));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var session = await OpenProtectedSessionAsync(assetHandler);
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://maps.example.test/scenes/protected-campus/tileset.json");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "caller-ambient-secret");

        using var response = await session.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, seenHops.Count);
        Assert.Equal(SecretToken, seenHops[0].SceneToken);
        Assert.Equal(SecretToken, seenHops[1].SceneToken);
        Assert.Null(seenHops[1].Authorization);
        Assert.False(response.RequestMessage!.Headers.Contains("X-Honua-Token"));
    }

    [Theory]
    [InlineData("https://evil.example.test/steal")]
    [InlineData("http://maps.example.test/scenes/protected-campus/v2/tileset.json")]
    [InlineData("https://user:pass@maps.example.test/scenes/protected-campus/v2/tileset.json")]
    [InlineData("https://maps.example.test/scenes/protected-campus-evil/tileset.json")]
    [InlineData("https://maps.example.test:8443/scenes/protected-campus/tileset.json")]
    public async Task Redirect_ToOutOfScopeTarget_StripsCredentialsAndFailsClosedByDefault(string redirectLocation)
    {
        var seenHops = new List<Uri?>();
        var assetHandler = new RecordingHandler((request, _) =>
        {
            seenHops.Add(request.RequestUri);
            return Task.FromResult(RedirectResponse(
                HttpStatusCode.Found,
                new Uri(redirectLocation, UriKind.Absolute)));
        });

        using var session = await OpenProtectedSessionAsync(assetHandler);
        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync("tileset.json"));

        Assert.Single(seenHops);
        Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OutOfScopeInitialRequestAndRedirect_WithAllowUnauthenticatedOutOfScope_StripAllAmbientCredentials()
    {
        var capturedHeaders = new List<HttpRequestHeaders>();
        var assetHandler = new RecordingHandler((request, _) =>
        {
            if (request.RequestUri!.Host == "maps.example.test")
            {
                return Task.FromResult(RedirectResponse(
                    HttpStatusCode.Found,
                    new Uri("https://public-cdn.example.test/shared/schema.json?token=echoed-secret", UriKind.Absolute)));
            }

            capturedHeaders.Add(request.Headers);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        using var session = await OpenProtectedSessionAsync(
            assetHandler,
            new HonuaSceneAssetSessionOptions
            {
                PreferredTransport = HonuaSceneCredentialTransportKind.Query,
                AllowUnauthenticatedOutOfScopeRequests = true,
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
            });

        using var initialOutOfScope = CreateRequestWithAmbientAuth("https://public-cdn.example.test/initial.json");
        using var initialResp = await session.SendAsync(initialOutOfScope);
        Assert.Equal(HttpStatusCode.OK, initialResp.StatusCode);

        using var redirectedOutOfScope = CreateRequestWithAmbientAuth("https://maps.example.test/scenes/protected-campus/tileset.json");
        using var redirectResp = await session.SendAsync(redirectedOutOfScope);
        Assert.Equal(HttpStatusCode.OK, redirectResp.StatusCode);

        Assert.Equal(2, capturedHeaders.Count);
        Assert.All(capturedHeaders, headers =>
        {
            Assert.Null(headers.Authorization);
            Assert.False(headers.Contains("X-API-Key"));
            Assert.False(headers.Contains("Cookie"));
            Assert.False(headers.Contains("Proxy-Authorization"));
            Assert.False(headers.Contains("X-Honua-Token"));
        });
    }

    [Fact]
    public async Task Reactive401Refresh_ReEvaluatesTargetAgainstNarrowedRefreshedScopesBeforeRetrying()
    {
        var envelopeCalls = 0;
        var assetCalls = 0;
        var seenTokens = new List<string?>();

        var acquisitionHandler = new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
            }

            envelopeCalls++;
            var token = envelopeCalls == 1 ? SecretToken : RotatedSecretToken;
            var prefix = envelopeCalls == 1 ? "/scenes/protected-campus/" : "/scenes/protected-campus/v2/";
            return Task.FromResult(JsonResponse(BuildScopedEnvelope(token, prefix, "[\"GET\",\"HEAD\"]")));
        });

        var assetHandler = new RecordingHandler((request, _) =>
        {
            assetCalls++;
            request.Headers.TryGetValues("X-Honua-Token", out var tokens);
            seenTokens.Add(tokens?.FirstOrDefault());
            return Task.FromResult(new HttpResponseMessage(
                assetCalls == 1 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK));
        });

        var client = CreateClient(acquisitionHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = new MutableTimeProvider(BaseNow), AssetInnerHandler = assetHandler });
        await session.EnsureAccessAsync();

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync("v1/tile.b3dm"));
        Assert.Equal(2, envelopeCalls);
        Assert.Equal(1, assetCalls);
        Assert.DoesNotContain(RotatedSecretToken, ex.Message, StringComparison.Ordinal);

        using var v2Response = await session.FetchAssetAsync("v2/tile.b3dm");
        Assert.Equal(HttpStatusCode.OK, v2Response.StatusCode);
        Assert.Equal([SecretToken, RotatedSecretToken], seenTokens);
    }

    [Fact]
    public async Task BodyBearingAuthorizedRequest_ReplaysContentAcross307RedirectAnd401RetryWithoutDisposingCallerContent()
    {
        var receivedBodies = new List<string>();
        var callIndex = 0;
        var discoveryHandler = new RecordingHandler((request, _) =>
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-protected.v1.json")
                : BuildScopedEnvelope(SecretToken, "/scenes/protected-campus/", "[\"POST\",\"GET\"]"))));

        var assetHandler = new RecordingHandler(async (request, ct) =>
        {
            receivedBodies.Add(await request.Content!.ReadAsStringAsync(ct));
            callIndex++;
            if (callIndex == 1)
            {
                return RedirectResponse(HttpStatusCode.TemporaryRedirect, new Uri("/scenes/protected-campus/v2/query", UriKind.Relative));
            }

            return new HttpResponseMessage(callIndex == 2 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
        });

        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = new MutableTimeProvider(BaseNow), AssetInnerHandler = assetHandler });
        await session.EnsureAccessAsync();

        using var callerContent = new StringContent("""{"bbox":[0,0,1,1]}""", Encoding.UTF8, "application/json");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://maps.example.test/scenes/protected-campus/query") { Content = callerContent };
        using var response = await session.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, receivedBodies.Count);
        Assert.All(receivedBodies, body => Assert.Equal("""{"bbox":[0,0,1,1]}""", body));
        // Caller-owned HttpContent must remain undisposed and readable after SendAsync.
        Assert.Equal("""{"bbox":[0,0,1,1]}""", await callerContent.ReadAsStringAsync());
    }

    [Fact]
    public async Task SuppliedAutoRedirectHandlers_AreRejectedFailClosed_WhileManualRedirectHandlersSucceed()
    {
        var discoveryHandler = new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json"))));
        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        var endpoint = resolution.Endpoints[0];

        using var autoSockets = new SocketsHttpHandler { AllowAutoRedirect = true };
        using var autoHttp = new HttpClientHandler { AllowAutoRedirect = true };
        using var wrappedAuto = new PassThroughDelegatingHandler { InnerHandler = autoSockets };

        Assert.Throws<HonuaHttpException>(() => client.CreateAssetSession(
            resolution,
            endpoint,
            new HonuaSceneAssetSessionOptions { AssetInnerHandler = autoSockets }));
        Assert.Throws<HonuaHttpException>(() => client.CreateAssetSession(
            resolution,
            endpoint,
            new HonuaSceneAssetSessionOptions { AssetInnerHandler = autoHttp }));
        Assert.Throws<HonuaHttpException>(() => client.CreateAssetSession(
            resolution,
            endpoint,
            new HonuaSceneAssetSessionOptions { AssetInnerHandler = wrappedAuto }));

        using var manualSockets = new SocketsHttpHandler { AllowAutoRedirect = false };
        using var session = client.CreateAssetSession(
            resolution,
            endpoint,
            new HonuaSceneAssetSessionOptions { AssetInnerHandler = manualSockets });

        Assert.Throws<HonuaHttpException>(() => session.CreateMessageHandler(autoHttp));
        using var safeHandler = session.CreateMessageHandler(manualSockets);
        Assert.NotNull(safeHandler);
    }

    [Fact]
    public async Task RedirectLoopExceedingMaxRedirects_AndMissingLocationHeader_ThrowHonuaHttpException()
    {
        var loopHandler = new RecordingHandler((_, _) =>
            Task.FromResult(RedirectResponse(
                HttpStatusCode.TemporaryRedirect,
                new Uri("/scenes/protected-campus/tileset.json", UriKind.Relative))));

        using var loopSession = await OpenProtectedSessionAsync(
            loopHandler,
            new HonuaSceneAssetSessionOptions { MaxRedirects = 2, TimeProvider = new MutableTimeProvider(BaseNow), AssetInnerHandler = loopHandler });

        var loopEx = await Assert.ThrowsAsync<HonuaHttpException>(() => loopSession.FetchAssetAsync("tileset.json"));
        Assert.Contains("maximum redirect", loopEx.Message, StringComparison.OrdinalIgnoreCase);

        var missingLocationHandler = new RecordingHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)));
        using var missingSession = await OpenProtectedSessionAsync(missingLocationHandler);

        var missingEx = await Assert.ThrowsAsync<HonuaHttpException>(() => missingSession.FetchAssetAsync("tileset.json"));
        Assert.Contains("Location", missingEx.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static HttpRequestMessage CreateRequestWithAmbientAuth(string uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "caller-secret");
        request.Headers.TryAddWithoutValidation("X-API-Key", "caller-api-key");
        request.Headers.TryAddWithoutValidation("Cookie", "session=caller-cookie");
        request.Headers.TryAddWithoutValidation("Proxy-Authorization", "Basic caller-proxy");
        request.Headers.TryAddWithoutValidation("X-Honua-Token", "stale-scene-token");
        return request;
    }

    private static string BuildScopedEnvelope(string token, string pathPrefix, string allowedMethodsJson) => $$"""
        {
          "sceneId": "protected-campus",
          "token": "{{token}}",
          "expiresAt": "2026-08-22T00:30:00+00:00",
          "refreshAfter": "2026-08-22T00:15:00+00:00",
          "allowedMethods": {{allowedMethodsJson}},
          "contractVersion": "2026-08-v1",
          "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
          "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "{{pathPrefix}}" }]
        }
        """;

    private sealed class PassThroughDelegatingHandler : DelegatingHandler;

    [Theory]
    [InlineData("https://maps.example.test", "http://maps.example.test", 1, false)]
    [InlineData("http://maps.example.test", "https://maps.example.test", 0, false)]
    [InlineData("http://127.0.0.1", "http://127.0.0.1", 1, true)]
    public async Task SceneToken_TravelsOverPlainHttpOnlyToLoopback(string issuer, string assets, int issued, bool opens)
    {
        const string Published = "https://maps.example.test";
        var tokenRequests = 0;
        var client = CreateClient(new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")
                    .Replace($"{Published}/scenes/protected-campus/access-envelope", $"{issuer}/scenes/protected-campus/access-envelope", StringComparison.Ordinal)
                    .Replace($"{Published}/scenes/protected-campus/tileset.json", $"{assets}/scenes/protected-campus/tileset.json", StringComparison.Ordinal)));
            }

            tokenRequests++;
            var origin = new Uri(assets);
            return Task.FromResult(JsonResponse(ReadContractFixture("scene-access-envelope.v1.json")
                .Replace("\"https\"", $"\"{origin.Scheme}\"", StringComparison.Ordinal)
                .Replace("maps.example.test", origin.Host, StringComparison.Ordinal)
                .Replace("443", $"{origin.Port}", StringComparison.Ordinal)));
        }));
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        var assetRequests = 0;
        using var assetHandler = new RecordingHandler((_, _) =>
        {
            assetRequests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var session = client.CreateAssetSession(resolution, resolution.Endpoints[0], new HonuaSceneAssetSessionOptions
        {
            TimeProvider = new MutableTimeProvider(BaseNow),
            AssetInnerHandler = assetHandler,
        });

        var failure = await Record.ExceptionAsync(() => session.FetchAssetAsync("tileset.json"));

        Assert.Equal(opens ? null : typeof(HonuaHttpException), failure?.GetType());
        Assert.Equal((issued, opens ? 1 : 0), (tokenRequests, assetRequests));
    }
}
