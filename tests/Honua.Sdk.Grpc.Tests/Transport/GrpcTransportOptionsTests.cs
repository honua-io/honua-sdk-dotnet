// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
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
    public async Task ExplicitGrpcWebTransport_OverCleartextHttp1Endpoint_Succeeds()
    {
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = server.CleartextGrpcWebOnlyAddress,
            EnableRetry = false,
            Transport = HonuaGrpcTransport.GrpcWeb,
        };
        using var client = new HonuaGrpcClient(Options.Create(options));

        var response = await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 });

        Assert.Single(response.Features);
    }

    [Fact]
    public async Task CallerSuppliedHandler_StaysUsableAfterTheClientIsDisposed()
    {
        using var callerHandler = server.CreateHandlerTrustingTestCertificate();
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = server.GrpcWebOnlyAddress,
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => callerHandler,
        };
        var client = new HonuaGrpcClient(Options.Create(options));
        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 });

        await client.DisposeAsync();

        using var invoker = new HttpMessageInvoker(callerHandler, disposeHandler: false);
        using var probe = new HttpRequestMessage(HttpMethod.Get, server.GrpcWebOnlyAddress);
        using var response = await invoker.SendAsync(probe, CancellationToken.None);
        Assert.NotNull(response);
    }

    [Fact]
    public void SuppliedHandlerThatFollowsRedirects_IsRefused()
    {
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = server.GrpcWebOnlyAddress,
            PrimaryHttpMessageHandlerFactory = () => new HttpClientHandler(),
        };

        Assert.Throws<HonuaConfigurationException>(() => new HonuaGrpcClient(Options.Create(options)));
    }

    [Fact]
    public void UndefinedTransport_IsRejected()
    {
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("https://honua.example.com"),
            Transport = (HonuaGrpcTransport)42,
        };

        Assert.Throws<HonuaConfigurationException>(() => new HonuaGrpcClient(Options.Create(options)));
    }

    [Fact]
    public async Task MaxReceiveMessageSize_RejectsLargerResponsesWithResourceExhausted()
    {
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = server.NativeAddress,
            EnableRetry = false,
            MaxReceiveMessageSize = 1024 * 1024,
        };
        using var client = new HonuaGrpcClient(Options.Create(options));

        var exception = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.QueryFeaturesAsync(
            new Models.QueryFeaturesRequest
            {
                ServiceId = "parcels",
                LayerId = 0,
                Where = FakeFeatureService.PayloadBytesFilter(2 * 1024 * 1024),
            }));

        Assert.Equal(StatusCode.ResourceExhausted, exception.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MaxReceiveMessageSize_MustBePositive(int size)
    {
        var options = new HonuaGrpcClientOptions { BaseAddress = new Uri("https://honua.example.com"), MaxReceiveMessageSize = size };

        Assert.Throws<HonuaConfigurationException>(() => new HonuaGrpcClient(Options.Create(options)));
    }

    [Fact]
    public void AddHonuaGrpc_FromConfiguration_BindsTransportAndReceiveLimit()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Grpc:BaseAddress"] = "https://honua.example.com",
                ["Grpc:Transport"] = "grpcweb",
                ["Grpc:MaxReceiveMessageSize"] = "33554432",
                ["Grpc:AllowedTileOrigins:0"] = "https://tiles.example.com",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddHonuaGrpc(configuration.GetSection("Grpc"));

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<HonuaGrpcClientOptions>>().Value;

        Assert.Equal(HonuaGrpcTransport.GrpcWeb, options.Transport);
        Assert.Equal(32 * 1024 * 1024, options.MaxReceiveMessageSize);
        Assert.Equal([new Uri("https://tiles.example.com")], options.AllowedTileOrigins);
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
