// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Grpc.Net.Client;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace Honua.Sdk.Grpc.Tests;

public sealed class HonuaSharedGrpcChannelTests
{
    [Fact]
    public async Task AddHonuaGrpc_SharesSingleChannelBetweenFeatureAndProcessClients()
    {
        var services = new ServiceCollection();
        services.AddHonuaGrpc(new Uri("https://grpc.example.com"), o => o.ApiKey = "k");

        await using var provider = services.BuildServiceProvider();
        var shared = provider.GetRequiredService<HonuaSharedGrpcChannel>();
        var feature = provider.GetRequiredService<IHonuaGrpcClient>();
        var process = provider.GetRequiredService<IHonuaProcessGrpcClient>();
        var scene = provider.GetRequiredService<IHonuaSceneGrpcClient>();

        Assert.NotNull(shared.Channel);
        Assert.NotNull(feature);
        Assert.NotNull(process);
        Assert.NotNull(scene);

        var ownedFeatureChannel = typeof(HonuaGrpcClient)
            .GetField("_ownedChannel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(feature);
        var ownedProcessChannel = typeof(HonuaProcessGrpcClient)
            .GetField("_ownedChannel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(process);
        var ownedSceneChannel = typeof(HonuaSceneGrpcClient)
            .GetField("_ownedChannel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(scene);
        Assert.Null(ownedFeatureChannel);
        Assert.Null(ownedProcessChannel);
        Assert.Null(ownedSceneChannel);
    }

    [Fact]
    public void AddHonuaGrpc_ConfigurationSectionAndPostConfigure_WorkTogether()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Grpc:BaseAddress"] = "https://grpc.example.com",
                ["Grpc:ApiKey"] = "from-config",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddHonuaGrpc(config.GetSection("Grpc"));
        services.PostConfigure<HonuaGrpcClientOptions>(o => o.ApiKey = "from-post");

        using var provider = services.BuildServiceProvider();
        Assert.Equal("from-post", provider.GetRequiredService<IOptions<HonuaGrpcClientOptions>>().Value.ApiKey);
    }

    [Fact]
    public async Task GrpcClients_ImplementIAsyncDisposable()
    {
        var options = Options.Create(new HonuaGrpcClientOptions { BaseAddress = new Uri("https://grpc.example.com") });
        await using var feature = new HonuaGrpcClient(options);
        await using var process = new HonuaProcessGrpcClient(options);
        await using var scene = new HonuaSceneGrpcClient(options);
        Assert.IsAssignableFrom<IAsyncDisposable>(feature);
        Assert.IsAssignableFrom<IAsyncDisposable>(process);
        Assert.IsAssignableFrom<IAsyncDisposable>(scene);
    }

    [Fact]
    public async Task AddHonuaGrpc_ReplacingIHonuaGrpcClient_DoesNotCastOrBreakFeatureInterfaces()
    {
        var services = new ServiceCollection();
        services.AddHonuaGrpc(new Uri("https://grpc.example.com"));
        var customGrpc = new Mock<IHonuaGrpcClient>().Object;
        services.AddSingleton<IHonuaGrpcClient>(customGrpc);

        await using var provider = services.BuildServiceProvider();
        Assert.Same(customGrpc, provider.GetRequiredService<IHonuaGrpcClient>());

        var featureClient = provider.GetRequiredService<IHonuaGrpcFeatureClient>();
        var replicaClient = provider.GetRequiredService<IFeatureReplicaPageClient>();
        var queryClient = provider.GetRequiredService<IHonuaFeatureQueryClient>();
        var keyedQueryClient = provider.GetRequiredKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.Grpc);
        var editClient = provider.GetRequiredService<IHonuaFeatureEditClient>();
        var keyedEditClient = provider.GetRequiredKeyedService<IHonuaFeatureEditClient>(FeatureProtocolIds.Grpc);
        var descriptorClient = provider.GetRequiredService<IHonuaFeatureDescriptorClient>();
        var keyedDescriptorClient = provider.GetRequiredKeyedService<IHonuaFeatureDescriptorClient>(FeatureProtocolIds.Grpc);
        var attachmentClient = provider.GetRequiredService<IHonuaFeatureAttachmentClient>();

        Assert.Same(featureClient, replicaClient);
        Assert.Same(featureClient, queryClient);
        Assert.Same(featureClient, keyedQueryClient);
        Assert.Same(featureClient, editClient);
        Assert.Same(featureClient, keyedEditClient);
        Assert.Same(featureClient, descriptorClient);
        Assert.Same(featureClient, keyedDescriptorClient);
        Assert.Same(featureClient, attachmentClient);
    }
}
