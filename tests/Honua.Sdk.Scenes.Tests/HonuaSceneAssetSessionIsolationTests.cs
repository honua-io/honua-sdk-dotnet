// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Scenes;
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
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-protected.v1.json")
                : ReadContractFixture("scene-access-envelope.v1.json").Replace("<opaque-token>", SecretToken, StringComparison.Ordinal))));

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

        AssertNoTokenInSessionOrSerializedOutputs(session, resolution, diagnostics);

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync("tileset.json"));
        Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToken, ex.ToString(), StringComparison.Ordinal);
        Assert.Contains("[redacted]", ex.Message, StringComparison.Ordinal);

        AssertOfflineManifestCredentialFree();
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Forbidden, HonuaFailureKind.Authorization)]
    [InlineData(false, null, HonuaFailureKind.Unknown)]
    public async Task AssetFailure_KeepsItsStatusAndKind(bool answered, HttpStatusCode? status, HonuaFailureKind kind)
    {
        var assetHandler = new RecordingHandler((_, _) => throw (answered
            ? new HttpRequestException("refused", null, HttpStatusCode.Forbidden)
            : new InvalidOperationException("The handler is not configured.")));
        var discoveryHandler = new RecordingHandler((request, _) =>
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-protected.v1.json")
                : ReadContractFixture("scene-access-envelope.v1.json").Replace("<opaque-token>", SecretToken, StringComparison.Ordinal))));
        var client = CreateClient(discoveryHandler);
        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            resolution,
            resolution.Endpoints[0],
            new HonuaSceneAssetSessionOptions { TimeProvider = new MutableTimeProvider(BaseNow), AssetInnerHandler = assetHandler });

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync("tileset.json"));

        Assert.Equal(status, failure.StatusCode);
        Assert.Equal(kind, failure.FailureKind);
    }

    [Fact]
    public async Task EnvelopeValidation_RejectsMismatchedSceneIdWrongContractVersionExpiredAndSchemeDowngrade()
    {
        var valid = ReadContractFixture("scene-access-envelope.v1.json")
            .Replace("<opaque-token>", SecretToken, StringComparison.Ordinal);

        await AssertEnvelopeRejectedAsync(valid.Replace("\"protected-campus\"", "\"other-scene\"", StringComparison.Ordinal), "sceneId");
        await AssertEnvelopeRejectedAsync(valid.Replace("2026-08-v1", "2099-01-v9", StringComparison.Ordinal), "contract version");
        await AssertEnvelopeRejectedAsync(valid.Replace("2026-08-22T00:15:00+00:00", "2026-08-21T23:59:00+00:00", StringComparison.Ordinal), "expired");
        await AssertEnvelopeRejectedAsync(valid.Replace("\"scheme\": \"https\"", "\"scheme\": \"http\"", StringComparison.Ordinal), "downgrade");
    }

    [Fact]
    public async Task PublicEndpointNonPostAffordanceOptionsValidationAndDisposedSession_FailClosed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaSceneAssetSessionOptions { MaxRedirects = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new HonuaSceneAssetSessionOptions { MaxRedirects = 11 });

        var publicClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-public.v1.json")))));
        var publicRes = await publicClient.ResolveSceneCatalogAsync("downtown-buildings");
        Assert.Throws<HonuaHttpException>(() => publicClient.CreateAssetSession(publicRes, publicRes.Endpoints[0]));

        var getAffordanceJson = ReadContractFixture("scene-resolve-protected.v1.json")
            .Replace("\"method\": \"POST\"", "\"method\": \"GET\"", StringComparison.Ordinal);
        var getClient = CreateClient(new RecordingHandler((_, _) => Task.FromResult(JsonResponse(getAffordanceJson))));
        var getRes = await getClient.ResolveSceneCatalogAsync("protected-campus");
        var getEx = Assert.Throws<HonuaHttpException>(() => getClient.CreateAssetSession(getRes, getRes.Endpoints[0]));
        Assert.Contains("POST", getEx.Message, StringComparison.Ordinal);

        await AssertQueryFallbackDisabledFailsClosedAsync();

        var session = await OpenProtectedSessionAsync(new RecordingHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        session.Dispose();

        Assert.Equal(HonuaSceneAssetSessionStatus.Disposed, session.GetSnapshot().Status);
        Assert.False(session.IsUriInScope(new Uri("https://maps.example.test/scenes/protected-campus/tileset.json")));
        await Assert.ThrowsAsync<HonuaHttpException>(() => session.EnsureAccessAsync());
        await Assert.ThrowsAsync<HonuaHttpException>(() => session.FetchAssetAsync("tileset.json"));
        Assert.Throws<HonuaHttpException>(() => session.CreateMessageHandler());
    }

    private static void AssertNoTokenInSessionOrSerializedOutputs(
        HonuaSceneAssetSession session,
        HonuaSceneCatalogResolution resolution,
        List<HonuaSceneAssetSessionSnapshot> diagnostics)
    {
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(session));
        Assert.DoesNotContain(SecretToken, session.ToString(), StringComparison.Ordinal);
        Assert.Contains("[redacted]", session.ToString(), StringComparison.Ordinal);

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
    }

    private static void AssertOfflineManifestCredentialFree()
    {
        var offlineFixture = File.ReadAllText(Path.Join(AppContext.BaseDirectory, "Fixtures", "Scenes", "offline-scene-package-manifest.json"));
        var manifest = HonuaScenePackageManifest.ParseJson(offlineFixture);
        Assert.DoesNotContain(SecretToken, offlineFixture, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", offlineFixture, StringComparison.OrdinalIgnoreCase);
        Assert.All(manifest.Assets, asset =>
        {
            Assert.DoesNotContain("token=", asset.Path ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("://", asset.Path ?? string.Empty, StringComparison.Ordinal);
        });
    }

    private static async Task AssertEnvelopeRejectedAsync(string envelopeJson, string expectedSubstring)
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

        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.EnsureAccessAsync());
        Assert.Contains(expectedSubstring, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SecretToken, ex.Message, StringComparison.Ordinal);
    }

    private static async Task AssertQueryFallbackDisabledFailsClosedAsync()
    {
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

        var client = CreateClient(new RecordingHandler((request, _) =>
            Task.FromResult(JsonResponse(request.Method == HttpMethod.Get
                ? ReadContractFixture("scene-resolve-protected.v1.json")
                : queryOnlyEnvelope))));
        var res = await client.ResolveSceneCatalogAsync("protected-campus");
        using var session = client.CreateAssetSession(
            res,
            res.Endpoints[0],
            new HonuaSceneAssetSessionOptions { AllowQueryTransportFallback = false, TimeProvider = new MutableTimeProvider(BaseNow) });
        var ex = await Assert.ThrowsAsync<HonuaHttpException>(() => session.EnsureAccessAsync());
        Assert.Contains("credential transport", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
