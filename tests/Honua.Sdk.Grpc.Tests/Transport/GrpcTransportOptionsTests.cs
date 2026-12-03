// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Grpc.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcTransportOptionsTests(InProcessGrpcServerFixture server)
    : IClassFixture<InProcessGrpcServerFixture>
{
    [Theory]
    [InlineData("https://honua.example.com", HonuaGrpcTransport.Automatic, HonuaGrpcTransport.GrpcWeb)]
    [InlineData("http://localhost:8081", HonuaGrpcTransport.Automatic, HonuaGrpcTransport.Native)]
    [InlineData("https://honua.example.com", HonuaGrpcTransport.Native, HonuaGrpcTransport.Native)]
    [InlineData("http://localhost:8080", HonuaGrpcTransport.GrpcWeb, HonuaGrpcTransport.GrpcWeb)]
    public void ResolveTransport_PicksGrpcWebForHttpsUnlessSetExplicitly(
        string address,
        HonuaGrpcTransport requested,
        HonuaGrpcTransport expected)
    {
        Assert.Equal(expected, HonuaGrpcChannelFactory.ResolveTransport(requested, new Uri(address)));
    }

    [Fact]
    public async Task ExplicitNativeTransport_AgainstEndpointCarryingOnlyGrpcWeb_Fails()
    {
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = server.GrpcWebOnlyAddress,
            EnableRetry = false,
            Transport = HonuaGrpcTransport.Native,
            PrimaryHttpMessageHandlerFactory = server.CreateHandlerTrustingTestCertificate,
        };
        using var client = new HonuaGrpcClient(Options.Create(options));

        await Assert.ThrowsAsync<HonuaGrpcException>(
            () => client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }));
    }

    [Fact]
    public void AddHonuaGrpc_FromConfiguration_BindsTransport()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Grpc:BaseAddress"] = "https://honua.example.com",
                ["Grpc:Transport"] = "grpcweb",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddHonuaGrpc(configuration.GetSection("Grpc"));

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<HonuaGrpcClientOptions>>().Value;

        Assert.Equal(HonuaGrpcTransport.GrpcWeb, options.Transport);
    }

    [Fact]
    public void AddHonuaGrpc_FromConfiguration_RejectsUnknownTransport()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Grpc:BaseAddress"] = "https://honua.example.com",
                ["Grpc:Transport"] = "carrier-pigeon",
            })
            .Build();
        var services = new ServiceCollection();

        Assert.Throws<HonuaConfigurationException>(() => services.AddHonuaGrpc(configuration.GetSection("Grpc")));
    }
}
