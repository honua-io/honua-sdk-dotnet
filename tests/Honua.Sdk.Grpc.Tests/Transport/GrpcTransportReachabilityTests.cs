// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc.Tests.Transport;

public sealed class GrpcTransportReachabilityTests(InProcessGrpcServerFixture server)
    : IClassFixture<InProcessGrpcServerFixture>
{
    private const int SixMegabytes = 6 * 1024 * 1024;

    [Fact]
    public async Task DefaultOptions_HttpsEndpointCarryingOnlyGrpcWeb_QueryFeaturesSucceeds()
    {
        using var client = new HonuaGrpcClient(Options.Create(OptionsFor(server.GrpcWebOnlyAddress)));

        var response = await client.QueryFeaturesAsync(LayerQuery(where: "1=1"));

        Assert.Single(response.Features);
    }

    [Fact]
    public async Task AddHonuaGrpc_HttpsEndpointCarryingOnlyGrpcWeb_ServerStreamingDeliversEveryPage()
    {
        var services = new ServiceCollection();
        services.AddHonuaGrpc(options => CopyInto(options, OptionsFor(server.GrpcWebOnlyAddress)));
        await using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaFeatureQueryClient>();

        var pages = new List<FeatureQueryResult>();
        await foreach (var page in client.QueryPagesAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
        }))
        {
            pages.Add(page);
        }

        Assert.Equal(FakeFeatureService.StreamPageCount, pages.Count);
        Assert.False(pages[^1].HasMoreResults);
    }

    [Theory]
    [InlineData("https")]
    [InlineData("http")]
    public async Task DefaultOptions_ResponseAboveFourMegabytes_IsReceived(string scheme)
    {
        var address = scheme == Uri.UriSchemeHttps ? server.GrpcWebOnlyAddress : server.NativeAddress;
        using var client = new HonuaGrpcClient(Options.Create(OptionsFor(address)));

        var response = await client.QueryFeaturesAsync(
            LayerQuery(FakeFeatureService.PayloadBytesFilter(SixMegabytes)));

        var payload = Assert.Single(response.Features).Attributes[FakeFeatureService.PayloadField];
        Assert.Equal(SixMegabytes, Assert.IsType<string>(payload).Length);
    }

    private HonuaGrpcClientOptions OptionsFor(Uri address) => new()
    {
        BaseAddress = address,
        EnableRetry = false,
        PrimaryHttpMessageHandlerFactory = address.Scheme == Uri.UriSchemeHttps
            ? server.CreateHandlerTrustingTestCertificate
            : null,
    };

    private static void CopyInto(HonuaGrpcClientOptions target, HonuaGrpcClientOptions source)
    {
        target.BaseAddress = source.BaseAddress;
        target.EnableRetry = source.EnableRetry;
        target.PrimaryHttpMessageHandlerFactory = source.PrimaryHttpMessageHandlerFactory;
    }

    private static Models.QueryFeaturesRequest LayerQuery(string where) => new()
    {
        ServiceId = "parcels",
        LayerId = 0,
        Where = where,
    };
}
