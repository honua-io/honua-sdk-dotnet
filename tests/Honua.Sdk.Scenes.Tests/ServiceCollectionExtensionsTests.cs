using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes.Extensions;
using Microsoft.Extensions.DependencyInjection;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddHonuaScenes_RegistersConcreteClientAndAbstraction()
    {
        var services = new ServiceCollection();

        services.AddHonuaScenes(options =>
        {
            options.BaseAddress = new Uri("https://api.honua.test");
            options.EnableRetry = false;
        });

        using var provider = services.BuildServiceProvider();
        var concrete = provider.GetRequiredService<HonuaSceneClient>();
        var abstraction = provider.GetRequiredService<IHonuaSceneClient>();

        Assert.NotNull(concrete);
        Assert.IsType<HonuaSceneClient>(abstraction);
    }

    [Fact]
    public async Task SceneClientAbstraction_SupportsCanonicalCatalogAndAssetSession()
    {
        var services = new ServiceCollection();
        services.AddHonuaScenes(options =>
        {
            options.BaseAddress = new Uri("https://maps.example.test");
            options.EnableRetry = false;
            options.PrimaryHttpMessageHandlerFactory = () => new RecordingHandler((request, _) =>
            {
                var path = request.RequestUri!.AbsolutePath;
                if (path == "/api/scenes")
                {
                    return Task.FromResult(JsonResponse(ReadContractFixture("scene-list.v1.json")));
                }

                if (path == "/api/scenes/downtown-buildings")
                {
                    return Task.FromResult(JsonResponse(ReadContractFixture("scene-metadata.v1.json")));
                }

                if (path == "/api/scenes/protected-campus/resolve")
                {
                    return Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")));
                }

                if (path == "/scenes/protected-campus/access-envelope")
                {
                    var now = DateTimeOffset.UtcNow;
                    var envelope = $$"""
                        {
                          "sceneId": "protected-campus",
                          "token": "fresh-opaque-token",
                          "expiresAt": "{{now.AddMinutes(15):O}}",
                          "refreshAfter": "{{now.AddMinutes(7):O}}",
                          "allowedMethods": ["GET", "HEAD"],
                          "contractVersion": "2026-08-v1",
                          "transports": [{"kind": "header", "name": "X-Honua-Token", "valueTemplate": "{token}", "preferred": true}],
                          "assetScopes": [{"scheme": "https", "host": "maps.example.test", "port": 443, "pathPrefix": "/scenes/protected-campus/"}]
                        }
                        """;
                    return Task.FromResult(JsonResponse(envelope));
                }

                throw new InvalidOperationException($"Unexpected path: {path}");
            });
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaSceneClient>();

        var scenes = await client.ListSceneCatalogAsync();
        Assert.Equal(2, scenes.Count);

        var metadata = await client.GetSceneCatalogAsync("downtown-buildings");
        Assert.Equal("downtown-buildings", metadata.Id);

        var resolution = await client.ResolveSceneCatalogAsync("protected-campus");
        var endpoint = resolution.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles, HonuaSceneEndpointFormats.Copc);
        Assert.NotNull(endpoint);

        using IHonuaSceneAssetSession session = await client.OpenAssetSessionAsync(resolution, endpoint!);
        Assert.Equal("protected-campus", session.SceneId);
        Assert.Equal(HonuaSceneAssetSessionStatus.Active, session.GetSnapshot().Status);
    }

    [Fact]
    public async Task LegacySceneClientImplementation_ThrowsNotSupportedForPromotedDefaults()
    {
        IHonuaSceneClient legacy = new LegacyOnlySceneClient();
        var endpoint = new HonuaSceneResolvedEndpoint
        {
            Kind = "tileset",
            EndpointFormat = HonuaSceneEndpointFormats.ThreeDTiles,
            Url = new Uri("https://maps.example.test/tileset.json"),
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => legacy.ListSceneCatalogAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => legacy.GetSceneCatalogAsync("scene-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => legacy.ResolveSceneCatalogAsync("scene-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => legacy.OpenAssetSessionAsync("scene-1", endpoint));
    }

    private sealed class LegacyOnlySceneClient : IHonuaSceneClient
    {
        public Task<IReadOnlyList<HonuaSceneSummary>> ListScenesAsync(
            HonuaSceneListRequest? request = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<HonuaSceneSummary>>([]);

        public Task<HonuaSceneMetadata> GetSceneAsync(string sceneId, CancellationToken cancellationToken = default)
            => Task.FromResult(new HonuaSceneMetadata { Id = sceneId, Name = sceneId });

        public Task<HonuaSceneResolution> ResolveSceneAsync(
            string sceneId,
            HonuaSceneResolveRequest? request = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new HonuaSceneResolution { SceneId = sceneId });
    }
}
