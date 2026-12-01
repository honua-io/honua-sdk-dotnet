// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Reflection;
using Grpc.Net.Client;
using Honua.Sdk.Grpc.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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

        Assert.NotNull(shared.Channel);
        Assert.NotNull(feature);
        Assert.NotNull(process);

        var ownedFeatureChannel = typeof(HonuaGrpcClient)
            .GetField("_ownedChannel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(feature);
        var ownedProcessChannel = typeof(HonuaProcessGrpcClient)
            .GetField("_ownedChannel", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(process);
        Assert.Null(ownedFeatureChannel);
        Assert.Null(ownedProcessChannel);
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
        Assert.IsAssignableFrom<IAsyncDisposable>(feature);
        Assert.IsAssignableFrom<IAsyncDisposable>(process);
    }
}
