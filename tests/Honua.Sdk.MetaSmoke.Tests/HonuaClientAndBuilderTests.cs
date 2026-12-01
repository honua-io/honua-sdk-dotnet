// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Cog;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.Processes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class HonuaClientAndBuilderTests
{
    private static readonly Uri BaseUri = new("https://honua.example.com");
    private static readonly Uri GrpcUri = new("https://grpc.honua.example.com");

    [Fact]
    public async Task HonuaClient_Create_ExposesNativeClientsAndDisposesCleanly()
    {
        await using var client = HonuaClient.Create(BaseUri, o =>
        {
            o.GrpcBaseAddress = GrpcUri;
            o.ApiKey = "test-key";
            o.EnableRetry = false;
        });

        Assert.NotNull(client.Grpc);
        Assert.NotNull(client.Admin);
        Assert.NotNull(client.Catalog);
        Assert.NotNull(client.Processes);
        Assert.NotNull(client.Cog);
        Assert.NotNull(client.OgcFeatures);
        var layer = client.Layer("parcels", 0);
        Assert.Equal(FeatureProtocolIds.Grpc, layer.Descriptor.Protocol);
    }

    [Fact]
    public void HonuaClient_CreateFromString_ThrowsAfterDispose()
    {
        var client = HonuaClient.Create("https://honua.example.com", o => o.EnableRetry = false);
        Assert.NotNull(client.Sources);
        client.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = client.Grpc);
    }

    [Fact]
    public void AddHonuaClient_BuilderChainsOptionalModulesAndRegistersIHonuaClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaClient(BaseUri, o =>
        {
            o.ApiKey = "builder-key";
            o.EnableRetry = false;
        })
        .AddCog()
        .AddScenes()
        .AddGeoServicesInterop()
        .AddOgcTiles();

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaClient>();

        Assert.NotNull(client.Cog);
        Assert.NotNull(provider.GetRequiredService<IHonuaSceneClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureServerClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcTilesClient>());
    }

    [Fact]
    public void AddHonuaClient_BindsConfigurationSectionAndHonorsPostConfigure()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Honua:BaseAddress"] = "https://honua.example.com",
                ["Honua:GrpcBaseAddress"] = "https://grpc.honua.example.com",
                ["Honua:ApiKey"] = "cfg-key",
                ["Honua:UseCog"] = "true",
                ["Honua:EnableRetry"] = "false",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddHonuaClient(config.GetSection("Honua"));
        services.PostConfigure<HonuaProcessesClientOptions>(o => o.ApiKey = "post-key");

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaCogClient>());
        Assert.Equal("post-key", provider.GetRequiredService<IOptions<HonuaProcessesClientOptions>>().Value.ApiKey);
    }
}
