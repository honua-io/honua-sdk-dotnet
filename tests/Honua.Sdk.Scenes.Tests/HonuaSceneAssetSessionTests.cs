// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Scenes.Exceptions;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class HonuaSceneAssetSessionTests
{
    [Fact]
    public async Task CreateAssetSession_ConsumesGoldenEnvelopeFixture_InvokesExactPostAndAuthorizesNestedAssets()
    {
        var acquisitions = new List<(HttpMethod Method, Uri? Uri, string? AuthHeader)>();
        var assetCalls = new List<(HttpMethod Method, Uri? Uri, string? SceneToken, string? Range)>();

        var discoveryHandler = new RecordingHandler((request, _) =>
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

        var assetHandler = new RecordingHandler((request, _) =>
        {
            request.Headers.TryGetValues("X-Honua-Token", out var tokens);
            assetCalls.Add((request.Method, request.RequestUri, tokens?.FirstOrDefault(), request.Headers.Range?.ToString()));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var client = CreateClient(discoveryHandler, new HonuaSceneClientOptions
        {
            BaseAddress = new Uri("https://maps.example.test"),
            BearerToken = "sdk-caller-bearer",
        });

        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        var endpoint = resolution.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles)!;

        using var session = client.CreateAssetSession(
            resolution,
            endpoint,
            new HonuaSceneAssetSessionOptions
            {
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
            });
        var snapshot = await session.EnsureAccessAsync();

        var acq = Assert.Single(acquisitions);
        Assert.Equal(HttpMethod.Post, acq.Method);
        Assert.Equal(new Uri("https://maps.example.test/scenes/protected-campus/access-envelope"), acq.Uri);
        Assert.Equal("Bearer sdk-caller-bearer", acq.AuthHeader);

        Assert.Equal(HonuaSceneAssetSessionStatus.Active, snapshot.Status);
        Assert.Equal(HonuaSceneAccessSessionContractVersions.V202608V1, snapshot.ContractVersion);
        Assert.Equal(HonuaSceneCredentialTransportKind.Header, snapshot.TransportKind);
        Assert.Equal(["GET", "HEAD"], snapshot.AllowedMethods);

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
    public async Task OpenAssetSessionAsync_UsesCustomServerAffordanceUrl_AndQueryTransportStripsTokenFromReturnedRequest()
    {
        Uri? actualPostUri = null;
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

        var discoveryHandler = new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(customResolve));
            }

            actualPostUri = request.RequestUri;
            var envelope = ReadContractFixture("scene-access-envelope.v1.json")
                .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);
            return Task.FromResult(JsonResponse(envelope));
        });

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
        const string copcEnvelope = """
            {
              "sceneId": "lidar-harbor",
              "token": "secret-copc-token-1234",
              "expiresAt": "2026-08-22T00:15:00+00:00",
              "refreshAfter": "2026-08-22T00:07:30+00:00",
              "allowedMethods": ["GET", "HEAD"],
              "contractVersion": "2026-08-v1",
              "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
              "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "/scenes/lidar-harbor/" }]
            }
            """;

        var seen = new List<(HttpMethod Method, string? Range, string? Token)>();
        var discoveryHandler = new RecordingHandler((request, _) =>
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-copc.v1.json")
                : copcEnvelope)));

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

        using var session = client.CreateAssetSession(
            resolution,
            copcEp,
            new HonuaSceneAssetSessionOptions
            {
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
            });
        await session.EnsureAccessAsync();

        using var httpClient = new HttpClient(session.CreateMessageHandler(assetHandler));
        using var headReq = new HttpRequestMessage(HttpMethod.Head, copcEp.Url);
        using var headResp = await httpClient.SendAsync(headReq);
        using var rangeReq = new HttpRequestMessage(HttpMethod.Get, copcEp.Url);
        rangeReq.Headers.Range = new RangeHeaderValue(0, 374);
        using var rangeResp = await httpClient.SendAsync(rangeReq);

        Assert.Equal(HttpStatusCode.OK, headResp.StatusCode);
        Assert.Equal(HttpStatusCode.PartialContent, rangeResp.StatusCode);
        Assert.Equal((HttpMethod.Head, (string?)null, "secret-copc-token-1234"), seen[0]);
        Assert.Equal((HttpMethod.Get, "bytes=0-374", "secret-copc-token-1234"), seen[1]);
    }

    [Fact]
    public async Task SingleFlightProactiveAndExplicitRefresh_DeduplicateAndHandleTransientVsUnauthorized()
    {
        var time = new MutableTimeProvider(BaseNow);
        var mode = "ok";
        var envelopeRequests = 0;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var handler = new RecordingHandler(async (request, ct) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json"));
            }

            if (mode == "503")
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            if (mode == "401")
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent($$"""{"token":"{{SecretToken}}","title":"revoked"}""", Encoding.UTF8, "application/json"),
                };
            }

            var call = Interlocked.Increment(ref envelopeRequests);
            if (call == 2)
            {
                await gate.Task.WaitAsync(ct);
            }

            var expires = time.GetUtcNow().AddMinutes(15);
            var refresh = time.GetUtcNow().AddMinutes(7);
            var payload = $$"""
                {
                  "sceneId": "protected-campus",
                  "token": "{{(call == 1 ? SecretToken : RotatedSecretToken)}}",
                  "expiresAt": "{{expires:O}}",
                  "refreshAfter": "{{refresh:O}}",
                  "allowedMethods": ["GET", "HEAD"],
                  "contractVersion": "2026-08-v1",
                  "transports": [{ "kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true }],
                  "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "/scenes/protected-campus/" }]
                }
                """;
            return JsonResponse(payload);
        });

        var client = CreateClient(handler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = time });
        await session.EnsureAccessAsync();

        // Advance past refreshAfter; concurrent callers share one in-flight refresh.
        time.Advance(TimeSpan.FromMinutes(8));
        var t1 = session.EnsureAccessAsync();
        var t2 = session.EnsureAccessAsync();
        gate.SetResult();
        var results = await Task.WhenAll(t1, t2);
        Assert.Equal(2, envelopeRequests);
        Assert.All(results, snap => Assert.Equal(2, snap.Generation));

        // Transient 503 during proactive refresh retains existing unexpired envelope.
        time.Advance(TimeSpan.FromMinutes(8));
        mode = "503";
        var kept = await session.EnsureAccessAsync();
        Assert.Equal(HonuaSceneAssetSessionStatus.Active, kept.Status);
        Assert.Equal(2, kept.Generation);

        // Unauthorized 401 invalidates active session and scrubs response body.
        mode = "401";
        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.RefreshAccessAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Equal(HonuaSceneAssetSessionStatus.Expired, session.GetSnapshot().Status);
        Assert.DoesNotContain(SecretToken, ex.ResponseBody ?? string.Empty, StringComparison.Ordinal);
    }
}
