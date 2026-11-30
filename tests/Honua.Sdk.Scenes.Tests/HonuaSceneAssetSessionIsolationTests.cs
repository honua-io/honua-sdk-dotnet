// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes.Exceptions;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class HonuaSceneAssetSessionIsolationTests
{
    [Fact]
    public async Task NonSerializationAndCredentialIsolation_ProveNoTokenLeaksInJsonLogsDiagnosticsExceptionsOrOfflineManifests()
    {
        var diagnostics = new List<HonuaSceneAssetSessionSnapshot>();
        var assetHandler = new RecordingHandler((_, _) =>
            throw new HttpRequestException($"Simulated transport failure echoing {SecretToken}"));

        var discoveryHandler = new RecordingHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
            }

            var envelopeJson = ReadContractFixture("scene-access-envelope.v1.json")
                .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);
            return Task.FromResult(JsonResponse(envelopeJson));
        });

        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");

        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions
            {
                TimeProvider = new MutableTimeProvider(BaseNow),
                AssetInnerHandler = assetHandler,
                OnSnapshotChanged = diagnostics.Add,
            });
        await session.EnsureAccessAsync();

        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(session));

        var sessionString = session.ToString();
        Assert.DoesNotContain(SecretToken, sessionString, StringComparison.Ordinal);
        Assert.Contains("[redacted]", sessionString, StringComparison.Ordinal);

        var resolutionJson = JsonSerializer.Serialize(resolution, HonuaSceneCatalogJsonContext.Default.HonuaSceneCatalogResolution);
        var snapshotJson = JsonSerializer.Serialize(session.GetSnapshot(), HonuaSceneCatalogJsonContext.Default.HonuaSceneAssetSessionSnapshot);
        Assert.DoesNotContain(SecretToken, resolutionJson, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, snapshotJson, StringComparison.Ordinal);
        Assert.NotEmpty(diagnostics);
        foreach (var diag in diagnostics)
        {
            var diagJson = JsonSerializer.Serialize(diag, HonuaSceneCatalogJsonContext.Default.HonuaSceneAssetSessionSnapshot);
            Assert.DoesNotContain(SecretToken, diagJson, StringComparison.Ordinal);
            Assert.DoesNotContain(SecretToken, diag.ToString(), StringComparison.Ordinal);
        }

        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync("tileset.json"));
        Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, ex.ToString(), StringComparison.Ordinal);
        Assert.Contains("[redacted]", ex.Message, StringComparison.Ordinal);

        var offlineFixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Scenes", "offline-scene-package-manifest.json"));
        var manifest = HonuaScenePackageManifest.ParseJson(offlineFixture);
        Assert.DoesNotContain(SecretToken, offlineFixture, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", offlineFixture, StringComparison.OrdinalIgnoreCase);
        Assert.All(manifest.Assets, asset =>
        {
            Assert.DoesNotContain("token=", asset.Path ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("://", asset.Path ?? string.Empty, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task EnvelopeValidation_RejectsMismatchedSceneIdWrongContractVersionExpiredAndSchemeDowngrade()
    {
        async Task AssertRejected(string envelopeJson, string expectedSubstring)
        {
            var handler = new RecordingHandler((request, _) =>
                Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                    ? ReadContractFixture("scene-resolve-protected.v1.json")
                    : envelopeJson)));

            var client = CreateClient(handler);
            var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
            using var session = client.CreateAssetSession(
                resolution,
                resolution.Endpoints[0],
                new HonuaSceneAssetSessionOptions { TimeProvider = new MutableTimeProvider(BaseNow) });

            var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => session.EnsureAccessAsync());
            Assert.Contains(expectedSubstring, ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
        }

        var valid = ReadContractFixture("scene-access-envelope.v1.json")
            .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);

        await AssertRejected(valid.Replace("\"protected-campus\"", "\"other-scene\"", StringComparison.Ordinal), "sceneId");
        await AssertRejected(valid.Replace("2026-08-v1", "2099-01-v9", StringComparison.Ordinal), "contract version");
        await AssertRejected(valid.Replace("2026-08-22T00:15:00+00:00", "2026-08-21T23:59:00+00:00", StringComparison.Ordinal), "expired");
        await AssertRejected(valid.Replace("\"scheme\": \"https\"", "\"scheme\": \"http\"", StringComparison.Ordinal), "downgrade");
    }

    [Fact]
    public async Task PublicEndpointNonPostAffordanceOptionsValidationAndDisposedSession_FailClosed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaSceneAssetSessionOptions { MaxRedirects = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaSceneAssetSessionOptions { MaxRedirects = 11 });

        var publicClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-public.v1.json")))));
        var publicRes = await publicClient.ResolveSceneCatalogAsync("downtown-buildings");
        Assert.Throws<HonuaSceneException>(() => publicClient.CreateAssetSession(publicRes, publicRes.Endpoints[0]));

        var getAffordanceJson = ReadContractFixture("scene-resolve-protected.v1.json")
            .Replace("\"method\": \"POST\"", "\"method\": \"GET\"", StringComparison.Ordinal);
        var getClient = CreateClient(new RecordingHandler((_, _) => Task.FromResult(JsonResponse(getAffordanceJson))));
        var getRes = await getClient.ResolveSceneCatalogAsync("protected-campus");
        var getEx = Assert.Throws<HonuaSceneException>(() => getClient.CreateAssetSession(getRes, getRes.Endpoints[0]));
        Assert.Contains("POST", getEx.Message, StringComparison.Ordinal);

        const string queryOnlyEnvelope = """
            {
              "sceneId": "protected-campus",
              "token": "secret-query-only",
              "expiresAt": "2026-08-22T00:15:00+00:00",
              "refreshAfter": "2026-08-22T00:07:30+00:00",
              "allowedMethods": ["GET", "HEAD"],
              "contractVersion": "2026-08-v1",
              "transports": [{ "kind": "query", "name": "token", "valueTemplate": "{token}", "preferred": true }],
              "assetScopes": [{ "scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "/scenes/protected-campus/" }]
            }
            """;

        var queryOnlyClient = CreateClient(new RecordingHandler((request, _) =>
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-protected.v1.json")
                : queryOnlyEnvelope))));
        var queryOnlyRes = await queryOnlyClient.ResolveSceneCatalogAsync("protected-campus");
        using var noQuerySession = queryOnlyClient.CreateAssetSession(
            queryOnlyRes,
            queryOnlyRes.Endpoints[0],
            new HonuaSceneAssetSessionOptions
            {
                AllowQueryTransportFallback = false,
                TimeProvider = new MutableTimeProvider(BaseNow),
            });
        var transportEx = await Assert.ThrowsAsync<HonuaSceneException>(() => noQuerySession.EnsureAccessAsync());
        Assert.Contains("credential transport", transportEx.Message, StringComparison.OrdinalIgnoreCase);

        var session = await OpenProtectedSessionAsync(new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        session.Dispose();

        Assert.Equal(HonuaSceneAssetSessionStatus.Disposed, session.GetSnapshot().Status);
        Assert.False(session.IsUriInScope(new Uri("https://maps.example.test/scenes/protected-campus/tileset.json")));
        await Assert.ThrowsAsync<HonuaSceneException>(() => session.EnsureAccessAsync());
        await Assert.ThrowsAsync<HonuaSceneException>(() => session.FetchAssetAsync("tileset.json"));
        Assert.Throws<HonuaSceneException>(() => session.CreateMessageHandler());
    }
}
