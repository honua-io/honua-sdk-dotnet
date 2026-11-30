// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Scenes.Exceptions;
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
        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync(badUri));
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

        await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync(nestedReference));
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

        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync(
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
        Assert.Equal("https://maps.example.test/scenes/protected-campus/v2/tileset.json", seenHops[1].Uri?.ToString());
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

        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync("tileset.json"));
        Assert.Single(seenHops);
        Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redirect_ToForeignOrigin_WithAllowUnauthenticatedOutOfScope_StripsAllCredentials()
    {
        var foreignRequests = new List<(Uri? Uri, bool HasSceneToken, bool HasAuthorization)>();
        var assetHandler = new RecordingHandler((request, _) =>
        {
            if (request.RequestUri!.Host == "maps.example.test")
            {
                return Task.FromResult(RedirectResponse(
                    HttpStatusCode.Found,
                    new Uri("https://public-cdn.example.test/shared/schema.json?token=echoed-secret", UriKind.Absolute)));
            }

            foreignRequests.Add((
                request.RequestUri,
                request.Headers.Contains("X-Honua-Token"),
                request.Headers.Authorization is not null));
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

        using var req = new HttpRequestMessage(HttpMethod.Get, "https://maps.example.test/scenes/protected-campus/tileset.json");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "caller-secret");

        using var response = await session.SendAsync(req);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var foreign = Assert.Single(foreignRequests);
        Assert.Equal("https://public-cdn.example.test/shared/schema.json", foreign.Uri?.ToString());
        Assert.False(foreign.HasSceneToken);
        Assert.False(foreign.HasAuthorization);
    }

    [Fact]
    public async Task Reactive401Refresh_ReEvaluatesTargetAgainstNarrowedRefreshedScopesBeforeRetrying()
    {
        var envelopeCallCount = 0;
        var assetCallCount = 0;
        var seenTokens = new List<string?>();

        var acquisitionHandler = new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
            }

            envelopeCallCount++;
            var token = envelopeCallCount == 1 ? SecretToken : RotatedSecretToken;
            var pathPrefix = envelopeCallCount == 1 ? "/scenes/protected-campus/" : "/scenes/protected-campus/v2/";
            var payload = $$"""
                {
                  "sceneId": "protected-campus",
                  "token": "{{token}}",
                  "expiresAt": "2026-08-22T00:30:00+00:00",
                  "refreshAfter": "2026-08-22T00:15:00+00:00",
                  "allowedMethods": ["GET", "HEAD"],
                  "contractVersion": "2026-08-v1",
                  "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
                  "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "{{pathPrefix}}" }]
                }
                """;
            return Task.FromResult(JsonResponse(payload));
        });

        var assetHandler = new RecordingHandler((request, _) =>
        {
            assetCallCount++;
            request.Headers.TryGetValues("X-Honua-Token", out var tokens);
            seenTokens.Add(tokens?.FirstOrDefault());
            return Task.FromResult(new HttpResponseMessage(
                assetCallCount == 1 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK));
        });

        var client = CreateClient(acquisitionHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions
            {
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
            });
        await session.EnsureAccessAsync();

        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync("v1/tile.b3dm"));
        Assert.Equal(2, envelopeCallCount);
        Assert.Equal(1, assetCallCount);
        Assert.Equal([SecretToken], seenTokens);
        Assert.DoesNotContain(RotatedSecretToken, ex.Message, StringComparison.Ordinal);

        using var v2Response = await session.FetchAssetAsync("v2/tile.b3dm");
        Assert.Equal(HttpStatusCode.OK, v2Response.StatusCode);
        Assert.Equal([SecretToken, RotatedSecretToken], seenTokens);
    }

    [Fact]
    public async Task RedirectLoopExceedingMaxRedirects_AndMissingLocationHeader_ThrowHonuaSceneException()
    {
        var loopHandler = new RecordingHandler((_, _) =>
            Task.FromResult(RedirectResponse(
                HttpStatusCode.TemporaryRedirect,
                new Uri("/scenes/protected-campus/tileset.json", UriKind.Relative))));

        using var loopSession = await OpenProtectedSessionAsync(
            loopHandler,
            new HonuaSceneAssetSessionOptions
            {
                MaxRedirects = 2,
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = loopHandler,
            });

        var loopEx = await Assert.ThrowsAsync<HonuaSceneException>(() => loopSession.FetchAssetAsync("tileset.json"));
        Assert.Contains("maximum redirect", loopEx.Message, StringComparison.OrdinalIgnoreCase);

        var missingLocationHandler = new RecordingHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)));
        using var missingSession = await OpenProtectedSessionAsync(missingLocationHandler);

        var missingEx = await Assert.ThrowsAsync<HonuaSceneException>(() => missingSession.FetchAssetAsync("tileset.json"));
        Assert.Contains("Location", missingEx.Message, StringComparison.OrdinalIgnoreCase);
    }
}
