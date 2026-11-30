// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Scenes.Exceptions;
using static Honua.Sdk.Scenes.Tests.SceneContractTestHelpers;

namespace Honua.Sdk.Scenes.Tests;

public sealed class HonuaSceneContractFixtureTests
{
    [Fact]
    public async Task ListSceneCatalogAsync_ConsumesGoldenListFixture_PreservingIndependentAxesAndAuth()
    {
        Uri? requestedUri = null;
        var handler = new RecordingHandler((request, _) =>
        {
            requestedUri = request.RequestUri;
            return Task.FromResult(JsonResponse(ReadContractFixture("scene-list.v1.json")));
        });
        var client = CreateClient(handler);

        var scenes = await client.ListSceneCatalogAsync(new HonuaSceneCatalogListRequest
        {
            ServingFormat = HonuaSceneServingFormats.ThreeDTiles,
            ContentKind = HonuaSceneContentKinds.Buildings,
            Capabilities = [HonuaSceneServingFormats.ThreeDTiles],
            IncludeDisabled = false,
        });

        Assert.Equal(
            "https://maps.example.test/api/scenes?capabilities=3d-tiles&servingFormat=3d-tiles&contentKind=buildings&includeDisabled=false",
            requestedUri?.ToString());
        Assert.Equal(2, scenes.Count);

        var buildings = scenes[0];
        Assert.Equal("downtown-buildings", buildings.Id);
        Assert.Equal("Downtown Buildings", buildings.Name);
        Assert.Equal("CityGML building footprints.", buildings.Description);
        Assert.Equal(HonuaSceneServingFormats.ThreeDTiles, buildings.ServingFormat);
        Assert.Equal(HonuaSceneContentKinds.Buildings, buildings.ContentKind);
        Assert.Equal(-157.87, buildings.Bounds!.MinLongitude, precision: 6);
        Assert.Equal(21.32, buildings.Bounds.MaxLatitude, precision: 6);
        Assert.Equal([HonuaSceneServingFormats.ThreeDTiles], buildings.Capabilities);
        Assert.False(buildings.Auth.RequiresAuthentication);
        Assert.Equal(BaseNow, buildings.UpdatedAt);

        var copc = scenes[1];
        Assert.Equal("lidar-harbor", copc.Id);
        Assert.Equal("Harbor LiDAR", copc.Name);
        Assert.Null(copc.Description);
        Assert.Equal(HonuaSceneServingFormats.Copc, copc.ServingFormat);
        Assert.Equal(HonuaSceneContentKinds.PointCloud, copc.ContentKind);
        Assert.Null(copc.Bounds);
        Assert.True(copc.Auth.RequiresAuthentication);
        Assert.Equal(["Bearer", "ApiKey"], copc.Auth.Schemes);
    }

    [Fact]
    public async Task GetSceneCatalogMetadataAsync_ConsumesGoldenMetadataFixture_PreservingLinksBoundsCenterAndAxes()
    {
        Uri? requestedUri = null;
        var handler = new RecordingHandler((request, _) =>
        {
            requestedUri = request.RequestUri;
            return Task.FromResult(JsonResponse(ReadContractFixture("scene-metadata.v1.json")));
        });
        var client = CreateClient(handler);

        var metadata = await client.GetSceneCatalogMetadataAsync("downtown-buildings");

        Assert.Equal("https://maps.example.test/api/scenes/downtown-buildings", requestedUri?.ToString());
        Assert.Equal("downtown-buildings", metadata.Id);
        Assert.Equal(HonuaSceneServingFormats.ThreeDTiles, metadata.ServingFormat);
        Assert.Equal(HonuaSceneContentKinds.Buildings, metadata.ContentKind);
        Assert.Equal(21.305, metadata.Center!.Latitude, precision: 6);
        Assert.Equal(-157.85500000000002, metadata.Center.Longitude, precision: 12);
        Assert.Equal(1200, metadata.Center.Height);
        Assert.Equal(2, metadata.Links.Count);
        Assert.Equal(new Uri("https://maps.example.test/api/scenes/downtown-buildings"), metadata.FindLink("self")?.Href);
        Assert.Equal(new Uri("https://maps.example.test/api/scenes/downtown-buildings/resolve"), metadata.FindLink("resolve")?.Href);
    }

    [Fact]
    public async Task ResolveSceneCatalogAsync_ConsumesGoldenPublicProtectedAndCopcFixtures()
    {
        var publicClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-public.v1.json")))));
        var publicRes = await publicClient.ResolveSceneCatalogAsync("downtown-buildings");

        Assert.Equal("downtown-buildings", publicRes.SceneId);
        Assert.Equal(HonuaSceneServingFormats.ThreeDTiles, publicRes.ServingFormat);
        Assert.Equal(HonuaSceneContentKinds.Buildings, publicRes.ContentKind);
        var publicEp = Assert.Single(publicRes.Endpoints);
        Assert.Equal(HonuaSceneEndpointFormats.ThreeDTiles, publicEp.EndpointFormat);
        Assert.Equal("application/json", publicEp.MediaType);
        Assert.False(publicEp.RequiresAuthentication);
        Assert.Null(publicEp.AccessSession);
        Assert.Same(publicEp, publicRes.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles));

        var protectedClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-protected.v1.json")))));
        var protectedRes = await protectedClient.ResolveSceneCatalogAsync("protected-campus");

        Assert.Equal(HonuaSceneContentKinds.Mesh, protectedRes.ContentKind);
        Assert.True(protectedRes.Auth.RequiresAuthentication);
        var protectedEp = Assert.Single(protectedRes.Endpoints);
        Assert.True(protectedEp.RequiresAuthentication);
        Assert.Equal(new Uri("https://maps.example.test/scenes/protected-campus/access-envelope"), protectedEp.AccessSession!.Href);
        Assert.Equal("POST", protectedEp.AccessSession.Method);

        var serialized = JsonSerializer.Serialize(protectedRes, HonuaSceneCatalogJsonContext.Default.HonuaSceneCatalogResolution);
        Assert.DoesNotContain("token", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("X-Honua-Token", serialized, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"method\":\"POST\"", serialized, StringComparison.Ordinal);

        var copcClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-copc.v1.json")))));
        var copcRes = await copcClient.ResolveSceneCatalogAsync("lidar-harbor");

        Assert.Equal(HonuaSceneServingFormats.Copc, copcRes.ServingFormat);
        Assert.Equal(HonuaSceneContentKinds.PointCloud, copcRes.ContentKind);
        var copcEp = Assert.Single(copcRes.Endpoints);
        Assert.Equal(HonuaSceneEndpointFormats.Copc, copcEp.EndpointFormat);
        Assert.Equal("application/vnd.laszip+copc", copcEp.MediaType);
        Assert.Equal(new Uri("https://maps.example.test/scenes/lidar-harbor/access-envelope"), copcEp.AccessSession!.Href);
        Assert.Same(copcEp, copcRes.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles, HonuaSceneEndpointFormats.Copc));
        Assert.Null(copcRes.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles));
    }

    [Fact]
    public async Task DiscoveryAndResolution_PreserveExactUnclassifiedAndUnknownContentKindsWithoutInference()
    {
        const string listPayload = """
            {
              "scenes": [
                { "id": "legacy-unclassified", "name": "Legacy", "servingFormat": "3d-tiles", "contentKind": "unclassified", "capabilities": ["3d-tiles"], "attribution": [], "auth": { "requiresAuthentication": false, "schemes": [] } },
                { "id": "future-semantic", "name": "Future", "servingFormat": "3d-tiles", "contentKind": "gaussian-splat-v2", "capabilities": ["3d-tiles"], "attribution": [], "auth": { "requiresAuthentication": false, "schemes": [] } }
              ]
            }
            """;
        const string metadataPayload = """
            { "id": "legacy-unclassified", "name": "Legacy", "servingFormat": "3d-tiles", "contentKind": "unclassified", "capabilities": ["3d-tiles"], "attribution": [], "auth": { "requiresAuthentication": false, "schemes": [] }, "links": [] }
            """;
        const string resolvePayload = """
            {
              "sceneId": "legacy-unclassified",
              "servingFormat": "3d-tiles",
              "contentKind": "unclassified",
              "endpoints": [{ "kind": "3d-tiles", "endpointFormat": "3d-tiles", "url": "https://maps.example.test/scenes/legacy-unclassified/tileset.json", "mediaType": "application/json", "requiresAuthentication": false }],
              "capabilities": ["3d-tiles"],
              "auth": { "requiresAuthentication": false, "schemes": [] }
            }
            """;

        var handler = new RecordingHandler((request, _) =>
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var body = path.EndsWith("/resolve", StringComparison.Ordinal)
                ? resolvePayload
                : path.EndsWith("/legacy-unclassified", StringComparison.Ordinal)
                    ? metadataPayload
                    : listPayload;
            return Task.FromResult(JsonResponse(body));
        });
        var client = CreateClient(handler);

        var summaries = await client.ListSceneCatalogAsync();
        Assert.Equal(HonuaSceneContentKinds.Unclassified, summaries[0].ContentKind);
        Assert.NotEqual("3d-object", summaries[0].ContentKind);
        Assert.Equal("gaussian-splat-v2", summaries[1].ContentKind);

        var metadata = await client.GetSceneCatalogMetadataAsync("legacy-unclassified");
        Assert.Equal(HonuaSceneContentKinds.Unclassified, metadata.ContentKind);

        var resolution = await client.ResolveSceneCatalogAsync("legacy-unclassified");
        Assert.Equal(HonuaSceneContentKinds.Unclassified, resolution.ContentKind);
    }

    [Fact]
    public async Task ResolveSceneCatalogAsync_NeverSynthesizesEndpointsAndRejectsUserInfoOrStrayCredentials()
    {
        const string suppressedPayload = """
            {
              "sceneId": "suppressed-scene",
              "servingFormat": "3d-tiles",
              "contentKind": "buildings",
              "tilesetUrl": "https://maps.example.test/scenes/suppressed-scene/tileset.json",
              "token": "leaked-should-never-enter-model",
              "endpoints": [],
              "capabilities": ["3d-tiles", "i3s", "quantized-mesh"],
              "auth": { "requiresAuthentication": false, "schemes": [] }
            }
            """;

        var suppressedClient = CreateClient(new RecordingHandler((_, _) => Task.FromResult(JsonResponse(suppressedPayload))));
        var suppressed = await suppressedClient.ResolveSceneCatalogAsync("suppressed-scene");
        Assert.Empty(suppressed.Endpoints);
        Assert.Null(suppressed.SelectEndpoint(HonuaSceneEndpointFormats.ThreeDTiles, HonuaSceneEndpointFormats.I3s));
        var json = JsonSerializer.Serialize(suppressed, HonuaSceneCatalogJsonContext.Default.HonuaSceneCatalogResolution);
        Assert.DoesNotContain("leaked-should-never-enter-model", json, StringComparison.Ordinal);

        const string userInfoResolve = """
            {
              "sceneId": "bad-scene",
              "endpoints": [{ "kind": "3d-tiles", "endpointFormat": "3d-tiles", "url": "https://user:pass@maps.example.test/scenes/bad-scene/tileset.json", "requiresAuthentication": false }],
              "capabilities": ["3d-tiles"],
              "auth": { "requiresAuthentication": false, "schemes": [] }
            }
            """;

        var badClient = CreateClient(new RecordingHandler((_, _) => Task.FromResult(JsonResponse(userInfoResolve))));
        var ex = await Assert.ThrowsAsync<HonuaSceneException>(() => badClient.ResolveSceneCatalogAsync("bad-scene"));
        Assert.Contains("malformed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CatalogMethods_PropagateCancellationHandleHttpErrorsAndValidateRequiredCapabilities()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cancelClient = CreateClient(new RecordingHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(JsonResponse("{}"));
        }));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelClient.ListSceneCatalogAsync(cancellationToken: cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelClient.GetSceneCatalogMetadataAsync("downtown-buildings", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelClient.ResolveSceneCatalogAsync("downtown-buildings", cancellationToken: cts.Token));

        var forbiddenClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("""{"title":"Forbidden"}""", Encoding.UTF8, "application/problem+json"),
            })));

        var forbiddenEx = await Assert.ThrowsAsync<HonuaSceneException>(() => forbiddenClient.ResolveSceneCatalogAsync("protected-campus"));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenEx.StatusCode);

        var publicClient = CreateClient(new RecordingHandler((_, _) =>
            Task.FromResult(JsonResponse(ReadContractFixture("scene-resolve-public.v1.json")))));
        var capEx = await Assert.ThrowsAsync<HonuaSceneException>(() => publicClient.ResolveSceneCatalogAsync(
            "downtown-buildings",
            new HonuaSceneCatalogResolveRequest { RequiredCapabilities = [HonuaSceneServingFormats.Copc] }));
        Assert.Contains("copc", capEx.Message, StringComparison.OrdinalIgnoreCase);
    }
}
