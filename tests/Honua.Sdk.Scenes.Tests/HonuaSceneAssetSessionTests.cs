// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes.Extensions;
using Microsoft.Extensions.DependencyInjection;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class HonuaSceneAssetSessionTests
{
    [Fact]
    public async Task CreateAssetSession_ConsumesGoldenEnvelopeFixture_InvokesExactPostAndAuthorizesNestedAssets()
    {
        var acquisitions = new List<(HttpMethod Method, Uri? Uri, string? AuthHeader)>();
        var assetCalls = new List<(HttpMethod Method, Uri? Uri, string? SceneToken, string? Range)>();
        var discoveryHandler = CreateProtectedDiscoveryHandler(acquisitions);
        var assetHandler = CreateAssetRecordingHandler(assetCalls);

        var client = CreateClient(discoveryHandler, new HonuaSceneClientOptions
        {
            BaseAddress = new Uri("https://maps.example.test"),
            BearerToken = "sdk-caller-bearer",
        });

        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        var endpoint = resolution.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles)!;
        using var session = client.CreateAssetSession(resolution, endpoint, DefaultSessionOptions(assetHandler));
        var snapshot = await session.EnsureAccessAsync();

        AssertAcquisitionAndSnapshot(acquisitions, snapshot);

        using var rootResp = await session.FetchAssetAsync(endpoint.Url);
        using var nestedResp = await session.FetchAssetAsync("nested/sub-tileset.json");
        using var httpClient = new HttpClient(session.CreateMessageHandler(assetHandler));
        using var tileReq = new HttpRequestMessage(HttpMethod.Get, session.ResolveAssetUri("tiles/0.b3dm"));
        tileReq.Headers.Range = new RangeHeaderValue(0, 511);
        using var tileResp = await httpClient.SendAsync(tileReq);

        Assert.Equal(3, assetCalls.Count);
        Assert.All(assetCalls, call => Assert.Equal(SecretToken, call.SceneToken));
        Assert.Equal("bytes=0-511", assetCalls[2].Range);
        Assert.False(tileReq.Headers.Contains("X-Honua-Token"));
        Assert.False(rootResp.RequestMessage!.Headers.Contains("X-Honua-Token"));
        Assert.False(nestedResp.RequestMessage!.Headers.Contains("X-Honua-Token"));
        Assert.False(tileResp.RequestMessage!.Headers.Contains("X-Honua-Token"));
    }

    [Fact]
    public async Task CreateAssetSession_UsesCustomServerAffordanceUrl_AndQueryTransportStripsTokenFromReturnedRequest()
    {
        Uri? actualPostUri = null;
        var discoveryHandler = CreateCustomAffordanceDiscoveryHandler(uri => actualPostUri = uri);

        Uri? wireUri = null;
        var assetHandler = new RecordingHandler((request, _) =>
        {
            wireUri = request.RequestUri;
            Assert.False(request.Headers.Contains("X-Honua-Token"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions
            {
                PreferredTransport = HonuaSceneCredentialTransportKind.Query,
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
            });
        await session.EnsureAccessAsync();

        Assert.Equal(new Uri("https://maps.example.test/custom-auth/v2/issue?channel=native"), actualPostUri);

        using var response = await session.FetchAssetAsync(
            new Uri("https://maps.example.test/scenes/protected-campus/tiles/0.b3dm?lod=2&token=stale"));

        Assert.Contains($"token={Uri.EscapeDataString(SecretToken)}", wireUri!.Query, StringComparison.Ordinal);
        Assert.DoesNotContain("stale", wireUri.Query, StringComparison.Ordinal);
        Assert.Equal("https://maps.example.test/scenes/protected-campus/tiles/0.b3dm?lod=2", response.RequestMessage!.RequestUri!.ToString());
    }

    [Fact]
    public async Task CopcProtectedEndpoint_AuthorizesHeadAndByteRangeRequestsThroughMessageHandler()
    {
        var seen = new List<(HttpMethod Method, string? Range, string? Token)>();
        var discoveryHandler = new RecordingHandler((request, _) =>
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-copc.v1.json")
                : BuildEnvelopeJson("lidar-harbor", "secret-copc-token-1234", BaseNow, "/scenes/lidar-harbor/"))));

        var assetHandler = new RecordingHandler((request, _) =>
        {
            request.Headers.TryGetValues("X-Honua-Token", out var tokens);
            seen.Add((request.Method, request.Headers.Range?.ToString(), tokens?.FirstOrDefault()));
            return Task.FromResult(new HttpResponseMessage(
                request.Method == HttpMethod.Head ? HttpStatusCode.OK : HttpStatusCode.PartialContent));
        });

        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("lidar-harbor");
        var copcEp = resolution.SelectEndpoint(HonuaSceneEndpointFormats.Copc)!;

        using var session = client.CreateAssetSession(resolution, copcEp, DefaultSessionOptions(assetHandler));
        await session.EnsureAccessAsync();

        using var httpClient = new HttpClient(session.CreateMessageHandler(assetHandler));
        using var headReq = new HttpRequestMessage(HttpMethod.Head, copcEp.Url);
        using var headResp = await httpClient.SendAsync(headReq);
        using var rangeReq = new HttpRequestMessage(HttpMethod.Get, copcEp.Url);
        rangeReq.Headers.Range = new RangeHeaderValue(0, 374);
        using var rangeResp = await httpClient.SendAsync(rangeReq);

        Assert.Equal(HttpStatusCode.OK, headResp.StatusCode);
        Assert.Equal(HttpStatusCode.PartialContent, rangeResp.StatusCode);
        Assert.Equal(HttpMethod.Head, seen[0].Method);
        Assert.Null(seen[0].Range);
        Assert.Equal("secret-copc-token-1234", seen[0].Token);
        Assert.Equal((HttpMethod.Get, "bytes=0-374", "secret-copc-token-1234"), seen[1]);
    }

    [Fact]
    public async Task SingleFlightProactiveAndExplicitRefresh_DeduplicateAndHandleTransientVsUnauthorized()
    {
        var time = new MutableTimeProvider(BaseNow);
        var state = new RefreshTestState();
        var client = CreateClient(CreateRefreshHandler(time, state));
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");

        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = time });
        await session.EnsureAccessAsync();

        time.Advance(TimeSpan.FromMinutes(8));
        var t1 = session.EnsureAccessAsync();
        var t2 = session.EnsureAccessAsync();
        state.Gate.SetResult();
        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(2, state.EnvelopeRequests);
        Assert.All(results, snap => Assert.Equal(2, snap.Generation));

        time.Advance(TimeSpan.FromMinutes(8));
        state.Mode = "503";
        var kept = await session.EnsureAccessAsync();
        Assert.Equal(HonuaSceneAssetSessionStatus.Active, kept.Status);
        Assert.Equal(2, kept.Generation);

        state.Mode = "401";
        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.RefreshAccessAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Equal(HonuaSceneAssetSessionStatus.Expired, session.GetSnapshot().Status);
        Assert.DoesNotContain(SecretToken, ex.ResponseBody ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProactiveRefresh_ViaDiPipeline_FallsBackToActiveEnvelopeOnHonuaHttpException()
    {
        var time = new MutableTimeProvider(BaseNow);
        var state = new RefreshTestState();
        var services = new ServiceCollection();
        services.AddHonuaScenes(options =>
        {
            options.BaseAddress = new Uri("https://maps.example.test");
            options.EnableRetry = false;
            options.PrimaryHttpMessageHandlerFactory = () => CreateTransportFailureRefreshHandler(time, state);
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaSceneClient>();
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = time });

        Assert.Equal(1, (await session.EnsureAccessAsync()).Generation);

        time.Advance(TimeSpan.FromMinutes(8));
        state.Mode = "transport-error";
        var kept = await session.EnsureAccessAsync();

        Assert.Equal(HonuaSceneAssetSessionStatus.Active, kept.Status);
        Assert.Equal(1, kept.Generation);

        var forcedEx = await Assert.ThrowsAsync<HonuaHttpException>(() => session.RefreshAccessAsync());
        Assert.Equal("transport_failure", forcedEx.MachineCode);
        Assert.True(forcedEx.Retryable);
    }

    [Fact]
    public async Task ForcedRefresh_HttpError_PreservesFailureReceiptAndScrubsSecretToken()
    {
        var time = new MutableTimeProvider(BaseNow);
        var state = new RefreshTestState();
        var client = CreateClient(CreateTransportFailureRefreshHandler(time, state));
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = time });
        await session.EnsureAccessAsync();

        state.Mode = "429-secret";
        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.RefreshAccessAsync());

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Equal(429, ex.FailureReceipt!.TransportStatus);
        Assert.Equal(HonuaFailureKind.Throttled, ex.FailureKind);
        Assert.Equal("RATE_LIMIT", ex.MachineCode);
        Assert.True(ex.Retryable);
        Assert.Equal(TimeSpan.FromSeconds(15), ex.RetryAfter);
        Assert.DoesNotContain(SecretToken, ex.CorrelationId ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, Assert.Single(ex.FieldErrors).Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"detail":"The session quota is used up.","token":"SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET.","token" : "SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET/1.","token":"SECRET\/1"}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET%2f1.","token":"SECRET/1"}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET.","token":["SECRET"]}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET.","to\u006ben":"SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up.","token":"other","passphrase":"SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up.","accessToken":"SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up.","token":"other","href":"https://tiles.example.test/a#access_token=SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up. See https://tiles.example.test/a?sig=SECRET for more."}""")]
    [InlineData("""{"detail":"The session quota is used up for Bearer SECRET."}""")]
    [InlineData("""{"detail":"The session quota is used up for 'Bearer SECRET'."}""")]
    [InlineData("""{"detail":"The session quota is used up (Authorization:Bearer SECRET)."}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET.","token":"Bearer SECRET"}""")]
    [InlineData("""{"detail":"The session quota is used up for SECRET.","cookie":"sid=SECRET; path=/"}""")]
    [InlineData("""{"error":{"message":"The session quota is used up for SECRET.","session":{"key":"SECRET"}}}""")]
    [InlineData("""{"title":"The session quota is used up","errors":[{"message":"No more for SECRET","value":"SECRET"}]}""")]
    [InlineData("""{"title":"The session quota is used up","detail":{"note":"SECRET"}}""")]
    public async Task RefusedSession_KeepsOnlyTheServersReason(string refusal)
    {
        var failure = await RefusalOfSessionAsync(refusal);

        Assert.StartsWith("The session quota is used up", failure.Message, StringComparison.Ordinal);
        Assert.Contains("The session quota is used up", failure.ResponseBody, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, $"{failure}{failure.ResponseBody}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"detail":"SECRET was refused.","token":"SECRET""")]
    [InlineData("""{"accessToken":"SECRET"}""")]
    [InlineData("""[{"detail":"SECRET was refused."}]""")]
    [InlineData("""{"detail":"\ud800","token":"SECRET"}""")]
    [InlineData("SECRET was refused.")]
    public async Task RefusedSession_WithoutAReadableReason_IsHiddenWhole(string refusal)
    {
        var failure = await RefusalOfSessionAsync(refusal);

        Assert.Equal("[redacted]", failure.ResponseBody);
        Assert.DoesNotContain(SecretToken, failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusedSession_TokenThatStartsWithAnother_IsRemovedWhole()
    {
        var failure = await RefusalOfSessionAsync("""{"detail":"No session for abcd-second-part.","token":"abcd","next":{"token":"abcd-second-part"}}""");

        Assert.Equal("No session for [redacted].", failure.Message);
    }

    [Fact]
    public async Task RefusedSession_ShortValue_DoesNotDamageTheReason()
    {
        var failure = await RefusalOfSessionAsync("""{"detail":"Not allowed.","realm":"a","limit":3}""");

        Assert.Equal("Not allowed.", failure.Message);
    }

    [Fact]
    public async Task RefusedSession_NeverReportsACommit()
    {
        Func<HttpResponseMessage>[] replies =
        [
            () => throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely."),
            () => new HttpResponseMessage(HttpStatusCode.InternalServerError),
        ];

        foreach (var reply in replies)
        {
            var failure = await RefusalOfSessionAsync(reply);

            Assert.False(failure.FailureReceipt.WriteMayHaveCommitted, failure.Message);
        }
    }

    [Fact]
    public async Task RefusedSession_ManyShortTokens_DoNotMakeTheBodyGrow()
    {
        var tokens = string.Join(',', "redacted[]".Select(static token => $$"""{"token":"{{token}}"}"""));

        var failure = await RefusalOfSessionAsync($$"""{"detail":"refused","next":[{{tokens}}]}""");

        Assert.InRange(failure.ResponseBody!.Length, 1, 100);
    }

    [Fact]
    public async Task RefusedSession_LongerThanAnyExplanation_IsHiddenWithoutReadingIt()
    {
        var failure = await RefusalOfSessionAsync($$"""{"detail":"{{new string('?', 20_000)}}"}""");

        Assert.Equal("[redacted]", failure.ResponseBody);
    }

    [Theory]
    [InlineData("SECRET\\\\/1", "SECRET/1")]
    [InlineData("SECRET\\\\u002f1", "SECRET/1")]
    [InlineData("SECRET%252F1", "SECRET/1")]
    [InlineData("SECRET&#x2F;1", "SECRET/1")]
    [InlineData("SECRET&amp;1", "SECRET&1")]
    [InlineData("%53%45CRET", "SECRET")]
    [InlineData("SECRET/1", "SECRET%2F1")]
    public async Task RefusedSession_CredentialSpelledInAnotherWay_IsMasked(string spelled, string credential)
    {
        var refusal = $$"""{"detail":"No session for {{spelled}}.","token":"{{credential}}"}""".Replace("%53%45CRET", PercentEncodedSecret, StringComparison.Ordinal);

        var failure = await RefusalOfSessionAsync(refusal);

        Assert.Equal("No session for [redacted].", failure.Message);
    }

    [Theory]
    [InlineData("The session quota is used up, token: SECRET")]
    [InlineData("The session quota is used up, password: hunter")]
    [InlineData("The session quota is used up for sig%3DSECRET")]
    [InlineData("The session quota is used up for {'accessToken':'SECRET'}")]
    [InlineData("The session quota is used up for Basic dXNlcjpwYXNzd29yZA==")]
    [InlineData("The session quota is used up, Authorization: Bearer \"SECRET\"")]
    [InlineData("The session quota is used up, Authorization: Token hunter")]
    [InlineData("The session quota is used up, Authorization: Token SECRET")]
    [InlineData("The session quota is used up, token=<SECRET>")]
    [InlineData("The session quota is used up, token: [SECRET]")]
    [InlineData("The session quota is used up, {\"tokens\":[\"SECRET\"]}")]
    [InlineData("The session quota is used up, \"code\":\"9f8e7d6c5b4a3f2e\"")]
    [InlineData("The session quota is used up, pass=hunter2")]
    [InlineData("The session quota is used up, https://tiles.example.test/a?token=hunter22")]
    [InlineData("The session quota is used up, /scenes/a?sceneId=1&token=hunter-demo")]
    [InlineData("The session quota is used up, url: https://tiles.example.test/a?api_key=hunter-demo")]
    [InlineData("The session quota is used up, bad request: {token=hunter22}")]
    [InlineData("The session quota is used up, Cookie theme=dark;session=hunter")]
    [InlineData("The session quota is used up, error_description=\"token=hunter22\"")]
    [InlineData("The session quota is used up, sessionid=hunter22")]
    [InlineData("The session quota is used up, accesscode=482913")]
    [InlineData("The session quota is used up, /callback?code=482913")]
    [InlineData("The session quota is used up, psk=hunter22")]
    [InlineData("The session quota is used up, hunter22$hunter33")]
    [InlineData("The session quota is used up, token\\X3Dhunter22")]
    [InlineData("The session quota is used up, https://svc:hunter22@tiles.example.test/a")]
    [InlineData("The session quota is used up, Bearer hun;ter2zz")]
    [InlineData("The session quota is used up, password=hun%26ter2zz")]
    [InlineData("The session quota is used up, password=hun%20ter2zz")]
    [InlineData("The session quota is used up, password=hun,ter2zz")]
    [InlineData("The session quota is used up, password='hun ter2zz'")]
    [InlineData("The session quota is used up, token 9f8e7d6c5b4a3f2e has expired")]
    [InlineData("The session quota is used up, the token '9f8e7d6c5b4a3f2e'")]
    [InlineData("The session quota is used up, session id 9f8e7d6c5b4a3f2e")]
    [InlineData("The session quota is used up, https://user:9f8e7d6c@tiles.example.test/a/9f8e7d6c5b4a3f2e/b")]
    [InlineData("The session quota is used up for eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJhIn0.c2ln")]
    public async Task RefusedSession_CredentialOnlyInTheReason_IsMasked(string reason)
    {
        var failure = await RefusalOfSessionAsync(JsonSerializer.Serialize(new { detail = reason }));

        Assert.StartsWith("The session quota is used up", failure.Message, StringComparison.Ordinal);
        Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
        foreach (var credential in new[] { SecretToken, "hunter", "hun", "ter2zz", "9f8e7d6c", "482913", "dXNlcjpwYXNzd29yZA", "eyJhbGciOiJIUzI1NiJ9", "c2ln" })
        {
            Assert.DoesNotContain(credential, WithoutStackTraces(failure), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Scene not found: downtown-2024")]
    [InlineData("Try again at: 2026-12-23T10:00:00Z")]
    [InlineData("Available again: 10:00:00")]
    [InlineData("Contact: support@example.test")]
    [InlineData("Password: too short.")]
    [InlineData("Password: please reset it.")]
    [InlineData("Your session expired, sign-in is required, with a limit of 1000 for EPSG:4326 and scene3d_v2.")]
    [InlineData("Bearer access is disabled.")]
    [InlineData("LiDAR-derived scenes need b3dm/pnts tiles or GeoJSONSeq, says Stewart McDougall of 2027.1.0-rc.3+build5 on iPhone15.")]
    [InlineData("Scene campus-3dtiles-v2_1 on tiles-eu-west-1a.example.test is closed until 10:00:00Z, try in 30seconds.")]
    [InlineData("The 1920x1080 view at 21.3069°N ended at 1709209845250.")]
    [InlineData("Authentifizierungsfehler: MaximumConcurrentSessionsExceeded.")]
    [InlineData("SceneNotFound: the tilesetJSON of layer12 uses 1.5MB and/or 80% of 2024-12-31.")]
    [InlineData("A Bearer token is required.")]
    [InlineData("Invalid token: expired.")]
    [InlineData("Missing key: sceneId.")]
    [InlineData("The Basic plan allows maxSessions=5.")]
    [InlineData("The scene accepts sessions again tomorrow. See https://tiles.example.test/help/sessions.")]
    public async Task RefusedSession_OrdinaryWords_StayReadable(string reason)
    {
        var refusal = JsonSerializer.Serialize(new
        {
            detail = reason,
            hint = "Sessions are limited: the scene accepts one, tomorrow again.",
            instance = "https://tiles.example.test/help/sessions",
            tokenType = "Bearer",
            token = "requ",
            session = new { state = "expired", limit = 1000 },
            auth = "required",
        });

        Assert.Equal(reason, (await RefusalOfSessionAsync(refusal)).Message);
    }

    [Fact]
    public async Task RefusedSession_LongestReason_IsMaskedQuickly()
    {
        foreach (var filler in new[] { "-", "a", "a-", "A", "%25", "&amp;", "a=", ": ", "eyJ.", "token=", "token:", "pass=x;", "token=%2525" })
        {
            var reason = string.Concat(Enumerable.Repeat(filler, 7_800 / filler.Length)) + "!";

            await RefusalOfSessionAsync(JsonSerializer.Serialize(new { detail = reason, note = reason[..100] })).WaitAsync(TimeSpan.FromSeconds(5));
            await RefusalOfSessionAsync(JsonSerializer.Serialize(new { detail = "No session.", note = reason })).WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Theory]
    [InlineData("""{"detail":"No session.","correlationId":"ID","traceId":"ID"}""")]
    [InlineData("""{"error":{"message":"No session.","correlationId":"ID"},"traceId":"ID"}""")]
    public async Task RefusedSession_CorrelationIdThatAnotherMemberRepeats_StaysReadable(string refusal)
    {
        const string id = "0b6c1d2e-3f4a-4b5c-8d6e-7f8091a2b3c4";

        var failure = await RefusalOfSessionAsync(refusal.Replace("ID\"", $"{id}\"", StringComparison.Ordinal));

        Assert.Contains(id, failure.ResponseBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusedSession_PathOfTheRefusedMember_StaysReadable()
    {
        var failure = await RefusalOfSessionAsync("""{"errors":[{"message":"No session.","path":"$.assetScopes[0].pathPrefix"}]}""");

        Assert.Contains("$.assetScopes[0].pathPrefix", failure.ResponseBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"detail":"No session for SECRET.","pass":"SECRET"}""")]
    [InlineData("""{"detail":"No session for summer-demo.","csrf":"summer-demo"}""")]
    [InlineData("""{"detail":"No session for dXNlcjpwYXNz.","header":"Basic dXNlcjpwYXNz"}""")]
    [InlineData("""{"detail":"No session for summer-demo.","requestUrl":"https://tiles.example.test/a?token=summer-demo"}""")]
    [InlineData("""{"detail":"No session for summer-demo.","header":"Bearer summer-demo"}""")]
    [InlineData("""{"detail":"No session for summer-demo.","connectionString":"Host=db;Password=summer-demo"}""")]
    [InlineData("""{"detail":"No session for summer-demo.","sessionid":"summer-demo"}""")]
    [InlineData("""{"detail":"No session for summer-demo.","refreshTokenV2":"summer-demo"}""")]
    [InlineData("""{"detail":"No session for 482913.","accessCode":"482913"}""")]
    [InlineData("""{"detail":"No session for opensesame.","grant":"opensesame"}""")]
    [InlineData("""{"detail":"No session for opensesame.","value":"opensesame"}""")]
    [InlineData("""{"detail":"No session for hunter2.","headers":[{"name":"Authorization","value":"hunter2"}]}""")]
    [InlineData("""{"detail":"No session for hunter2.","authorization":"Bearer hunter2"}""")]
    [InlineData("""{"detail":"No session for 9f8e7d6c5b4a3f2e.","code":"9f8e7d6c5b4a3f2e"}""")]
    public async Task RefusedSession_CredentialUnderAnyName_IsMasked(string refusal)
    {
        var failure = await RefusalOfSessionAsync(refusal);

        Assert.Equal("No session for [redacted].", failure.Message);
        Assert.DoesNotContain("9f8e7d6c5b4a3f2e", failure.ToString() + failure.ResponseBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusedSession_KeepsTheCorrelationId()
    {
        const string id = "0b6cf3c1-52d4-4a52-9f0e-7a3f8f3f2f10";

        var failure = await RefusalOfSessionAsync($$"""{"detail":"No session.","correlationId":"{{id}}"}""");

        Assert.Contains(id, failure.ResponseBody, StringComparison.Ordinal);
    }

    [Fact]
    public void ScrubSecret_SecretThatLooksLikeAnEscape_IsRemoved()
        => Assert.Equal("no session for '[redacted]'", HonuaSceneUriSecurity.ScrubSecret("no session for 'abcdefgh\\'", "abcdefgh\\"));

    [Theory]
    [InlineData("no session for a/b")]
    [InlineData("no session for a%2Fb")]
    [InlineData("no session for a%2fb")]
    [InlineData("no session for a%252Fb")]
    [InlineData("no session for a\\/b")]
    [InlineData("no session for a&#47;b")]
    public void ScrubSecret_RemovesEverySpellingOfTheSecret(string text)
        => Assert.Equal("no session for [redacted]", HonuaSceneUriSecurity.ScrubSecret(text, "a/b"));

    private static string PercentEncodedSecret => string.Concat(SecretToken.Select(static letter => $"%{(int)letter:X2}"));

    private static Task<HonuaHttpException> RefusalOfSessionAsync(string refusal) => RefusalOfSessionAsync(() => new HttpResponseMessage(HttpStatusCode.TooManyRequests)
    {
        Content = new StringContent(refusal.Replace("SECRET", SecretToken, StringComparison.Ordinal), Encoding.UTF8, "application/json"),
    });

    private static async Task<HonuaHttpException> RefusalOfSessionAsync(Func<HttpResponseMessage> refuse)
    {
        var client = CreateClient(new RecordingHandler((request, _) => Task.FromResult(request.Method == HttpMethod.Get
            ? JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json"))
            : refuse())));
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(resolution, resolution.Endpoints[0]);

        return await Assert.ThrowsAsync<HonuaHttpException>(() => session.EnsureAccessAsync());
    }

    // A stack trace names source files, whose path can hold any text.
    private static string WithoutStackTraces(Exception failure)
    {
        var text = failure.ToString();
        for (var part = failure; part is not null; part = part.InnerException)
        {
            text = part.StackTrace is { Length: > 0 } trace ? text.Replace(trace, string.Empty, StringComparison.Ordinal) : text;
        }

        return text;
    }

    private static RecordingHandler CreateTransportFailureRefreshHandler(MutableTimeProvider time, RefreshTestState state) => new((request, _) =>
    {
        if (request.Method == HttpMethod.Get)
        {
            return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
        }

        if (state.Mode == "transport-error")
        {
            throw new HttpRequestException("simulated transient socket drop");
        }

        if (state.Mode == "429-secret")
        {
            return Task.FromResult(CreateThrottledSecretResponse());
        }

        return Task.FromResult(JsonResponse(
            BuildEnvelopeJson("protected-campus", SecretToken, time.GetUtcNow(), "/scenes/protected-campus/")));
    });

    private static HttpResponseMessage CreateThrottledSecretResponse()
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent(
                $$"""{"code":"RATE_LIMIT","correlationId":"corr-{{SecretToken}}","errors":[{"fieldId":"scope","message":"quota hit for {{SecretToken}}"}]}""",
                Encoding.UTF8,
                "application/json"),
        };
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(15));
        response.Headers.Add("X-Request-Id", "req-scene-429");
        return response;
    }

    private static HonuaSceneAssetSessionOptions DefaultSessionOptions(HttpMessageHandler assetHandler) => new()
    {
        TimeProvider = new MutableTimeProvider(BaseNow),
        AssetInnerHandler = assetHandler,
    };

    private static RecordingHandler CreateProtectedDiscoveryHandler(
        List<(HttpMethod Method, Uri? Uri, string? AuthHeader)> acquisitions) => new((request, _) =>
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        if (request.Method == HttpMethod.Get && path == "/api/scenes/protected-campus/resolve")
        {
            return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
        }

        acquisitions.Add((request.Method, request.RequestUri, request.Headers.Authorization?.ToString()));
        var envelope = ReadContractFixture("scene-access-envelope.v1.json")
            .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);
        return Task.FromResult(JsonResponse(envelope));
    });

    private static RecordingHandler CreateAssetRecordingHandler(
        List<(HttpMethod Method, Uri? Uri, string? SceneToken, string? Range)> assetCalls) => new((request, _) =>
    {
        request.Headers.TryGetValues("X-Honua-Token", out var tokens);
        assetCalls.Add((request.Method, request.RequestUri, tokens?.FirstOrDefault(), request.Headers.Range?.ToString()));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
    });

    private static void AssertAcquisitionAndSnapshot(
        List<(HttpMethod Method, Uri? Uri, string? AuthHeader)> acquisitions,
        HonuaSceneAssetSessionSnapshot snapshot)
    {
        var acq = Assert.Single(acquisitions);
        Assert.Equal(HttpMethod.Post, acq.Method);
        Assert.Equal(new Uri("https://maps.example.test/scenes/protected-campus/access-envelope"), acq.Uri);
        Assert.Equal("Bearer sdk-caller-bearer", acq.AuthHeader);
        Assert.Equal(HonuaSceneAssetSessionStatus.Active, snapshot.Status);
        Assert.Equal(HonuaSceneAccessSessionContractVersions.V202608V1, snapshot.ContractVersion);
        Assert.Equal(HonuaSceneCredentialTransportKind.Header, snapshot.TransportKind);
        Assert.Equal(["GET", "HEAD"], snapshot.AllowedMethods);
    }

    private static RecordingHandler CreateCustomAffordanceDiscoveryHandler(Action<Uri?> onPost)
    {
        const string customResolve = """
            {
              "sceneId": "protected-campus",
              "servingFormat": "3d-tiles",
              "contentKind": "mesh",
              "endpoints": [
                {
                  "kind": "3d-tiles",
                  "endpointFormat": "3d-tiles",
                  "url": "https://maps.example.test/scenes/protected-campus/tileset.json",
                  "requiresAuthentication": true,
                  "accessSession": { "href": "https://maps.example.test/custom-auth/v2/issue?channel=native", "method": "POST" }
                }
              ],
              "capabilities": ["3d-tiles"],
              "auth": { "requiresAuthentication": true, "schemes": ["Bearer"] }
            }
            """;

        return new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(customResolve));
            }

            onPost(request.RequestUri);
            var envelope = ReadContractFixture("scene-access-envelope.v1.json")
                .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);
            return Task.FromResult(JsonResponse(envelope));
        });
    }

    private static RecordingHandler CreateRefreshHandler(MutableTimeProvider time, RefreshTestState state) => new(async (request, ct) =>
    {
        if (request.Method == HttpMethod.Get)
        {
            return JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json"));
        }

        if (state.Mode == "503")
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        if (state.Mode == "401")
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent($$"""{"token":"{{SecretToken}}","title":"revoked"}""", Encoding.UTF8, "application/json"),
            };
        }

        var call = Interlocked.Increment(ref state.EnvelopeRequests);
        if (call == 2)
        {
            await state.Gate.Task.WaitAsync(ct);
        }

        var token = call == 1 ? SecretToken : RotatedSecretToken;
        return JsonResponse(BuildEnvelopeJson("protected-campus", token, time.GetUtcNow(), "/scenes/protected-campus/"));
    });

    private static string BuildEnvelopeJson(string sceneId, string token, DateTimeOffset now, string pathPrefix) => $$"""
        {
          "sceneId": "{{sceneId}}",
          "token": "{{token}}",
          "expiresAt": "{{now.AddMinutes(15):O}}",
          "refreshAfter": "{{now.AddMinutes(7):O}}",
          "allowedMethods": ["GET", "HEAD"],
          "contractVersion": "2026-08-v1",
          "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
          "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "{{pathPrefix}}" }]
        }
        """;

    private sealed class RefreshTestState
    {
        public string Mode { get; set; } = "ok";

        public int EnvelopeRequests;

        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
