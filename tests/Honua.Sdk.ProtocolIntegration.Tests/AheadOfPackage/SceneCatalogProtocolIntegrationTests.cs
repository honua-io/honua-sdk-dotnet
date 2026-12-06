// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Scenes;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.ProtocolIntegration.Tests;

// This fact compiles under AheadOfPackage because the installed certification
// consumer compiles only top-level files against the pinned published package,
// which predates canonical scene catalog and gRPC scene delivery APIs.
[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class SceneCatalogProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    [ProtocolIntegrationFact(false, ProtocolIntegrationRequiredFixture.Scene)]
    public async Task SceneCatalog_ListGetResolveAndOptionalAccessSession_RoundTrip()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var sceneId = _fixture.Options.SceneId!;

        var summaries = await _fixture.SceneClient.ListSceneCatalogAsync(
            new HonuaSceneCatalogListRequest(),
            timeout.Token).ConfigureAwait(false);
        Assert.Contains(summaries, summary => string.Equals(summary.Id, sceneId, StringComparison.OrdinalIgnoreCase));

        var metadata = await _fixture.SceneClient.GetSceneCatalogAsync(sceneId, timeout.Token).ConfigureAwait(false);
        Assert.Equal(sceneId, metadata.Id);

        var resolution = await _fixture.SceneClient.ResolveSceneCatalogAsync(
            sceneId,
            new HonuaSceneCatalogResolveRequest(),
            timeout.Token).ConfigureAwait(false);
        Assert.Equal(sceneId, resolution.SceneId);

        var protectedEndpoint = resolution.Endpoints.FirstOrDefault(
            static endpoint => endpoint.RequiresAuthentication && endpoint.AccessSession is not null);
        if (protectedEndpoint is not null)
        {
            await using var session = await _fixture.SceneClient.OpenAssetSessionAsync(
                resolution,
                protectedEndpoint,
                timeout.Token).ConfigureAwait(false);
            var snapshot = await session.EnsureAccessAsync(timeout.Token).ConfigureAwait(false);
            Assert.Equal(HonuaSceneAssetSessionStatus.Active, snapshot.Status);
        }
    }

    [ProtocolIntegrationFact(false, ProtocolIntegrationRequiredFixture.Scene)]
    public async Task SceneGrpc_ListGetResolveAndOptionalTileDelivery_RoundTrip()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var sceneId = _fixture.Options.SceneId!;

        await using var services = new ServiceCollection()
            .AddHonuaGrpc(options =>
            {
                options.BaseAddress = _fixture.GrpcBaseUri;
                options.ApiKey = _fixture.Options.ApiKey;
                options.BearerToken = _fixture.Options.BearerToken;
            })
            .BuildServiceProvider();
        var sceneGrpc = services.GetRequiredService<IHonuaSceneGrpcClient>();

        var list = await sceneGrpc.ListScenesAsync(cancellationToken: timeout.Token).ConfigureAwait(false);
        Assert.Contains(list.Scenes, scene => string.Equals(scene.Id, sceneId, StringComparison.OrdinalIgnoreCase));

        var metadata = await sceneGrpc.GetSceneAsync(sceneId, timeout.Token).ConfigureAwait(false);
        Assert.Equal(sceneId, metadata.Id);

        var resolution = await sceneGrpc.ResolveSceneAsync(sceneId, timeout.Token).ConfigureAwait(false);
        Assert.Equal(sceneId, resolution.SceneId);

        var tileEndpoint = resolution.SelectGrpcTileEndpoint();
        if (tileEndpoint?.GrpcTile is { } delivery)
        {
            await using var tiles = sceneGrpc.OpenTileDelivery(delivery);
            Assert.Equal(sceneId, tiles.SceneId);
            await foreach (var tile in tiles.StreamTilesAsync(cancellationToken: timeout.Token).ConfigureAwait(false))
            {
                Assert.False(string.IsNullOrWhiteSpace(tile.Node.NodeId));
                break;
            }
        }
    }
}
