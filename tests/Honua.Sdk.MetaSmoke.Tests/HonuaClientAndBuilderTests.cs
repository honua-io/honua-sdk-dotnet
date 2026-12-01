// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Cog;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Extensions;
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
        .AddOgcTiles()
        .AddFeatureStream()
        .AddTemporal()
        .AddStaticMap()
        .AddPrinting();

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaClient>();

        Assert.NotNull(client.Cog);
        Assert.NotNull(client.FeatureStream);
        Assert.Same(client.FeatureStream, client.FeatureStream);
        Assert.NotNull(client.Temporal);
        Assert.NotNull(client.StaticMap);
        Assert.NotNull(client.Printing);
        Assert.NotNull(provider.GetRequiredService<IHonuaSceneClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureServerClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcTilesClient>());
        Assert.Equal("builder-key", provider.GetRequiredService<IOptions<HonuaFeatureStreamClientOptions>>().Value.ApiKey);
        Assert.Equal("builder-key", provider.GetRequiredService<IOptions<HonuaTemporalClientOptions>>().Value.ApiKey);
    }

    [Fact]
    public void CustomIHonuaBuilder_InheritsSharedOptionsWithoutConcreteDowncast()
    {
        var services = new ServiceCollection();
        IHonuaBuilder customBuilder = new CustomHonuaBuilder(
            services,
            new HonuaSdkOptions
            {
                BaseAddress = BaseUri,
                ApiKey = "custom-builder-key",
                EnableRetry = false,
            });

        customBuilder.AddTemporal().AddFeatureStream();

        using var provider = services.BuildServiceProvider();
        Assert.Equal("custom-builder-key", provider.GetRequiredService<IOptions<HonuaTemporalClientOptions>>().Value.ApiKey);
        Assert.Equal("custom-builder-key", provider.GetRequiredService<IOptions<HonuaFeatureStreamClientOptions>>().Value.ApiKey);
    }

    [Fact]
    public void RootNamespaceOverloads_RegisterWave2ClientsFromUriAndConfigurationSection()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Honua:BaseAddress"] = BaseUri.AbsoluteUri,
                ["Honua:ApiKey"] = "wave2-key",
                ["Honua:EnableRetry"] = "false",
            })
            .Build();
        var section = config.GetSection("Honua");

        var uriServices = new ServiceCollection();
        uriServices.AddHonuaFeatureStream(BaseUri);
        uriServices.AddHonuaTemporal(BaseUri, o => o.EnableRetry = false);
        uriServices.AddHonuaStaticMap(BaseUri, o => o.EnableRetry = false);
        uriServices.AddHonuaPrinting(BaseUri, o => o.EnableRetry = false);

        using (var uriProvider = uriServices.BuildServiceProvider())
        {
            Assert.NotNull(uriProvider.GetRequiredService<IHonuaFeatureStreamClient>());
            Assert.NotNull(uriProvider.GetRequiredService<IHonuaTemporalClient>());
            Assert.NotNull(uriProvider.GetRequiredService<IHonuaStaticMapClient>());
            Assert.NotNull(uriProvider.GetRequiredService<IHonuaPrintingClient>());
        }

        var cfgServices = new ServiceCollection();
        cfgServices.AddHonuaFeatureStream(section);
        cfgServices.AddHonuaTemporal(section);
        cfgServices.AddHonuaStaticMap(section);
        cfgServices.AddHonuaPrinting(section);

        using var cfgProvider = cfgServices.BuildServiceProvider();
        Assert.Equal("wave2-key", cfgProvider.GetRequiredService<IOptions<HonuaFeatureStreamClientOptions>>().Value.ApiKey);
        Assert.Equal("wave2-key", cfgProvider.GetRequiredService<IOptions<HonuaTemporalClientOptions>>().Value.ApiKey);
        Assert.NotNull(cfgProvider.GetRequiredService<IHonuaStaticMapClient>());
        Assert.NotNull(cfgProvider.GetRequiredService<IHonuaPrintingClient>());
    }

    private sealed class CustomHonuaBuilder(IServiceCollection services, HonuaSdkOptions sharedOptions) : IHonuaBuilder
    {
        public IServiceCollection Services { get; } = services;

        public HonuaSdkOptions SharedOptions { get; } = sharedOptions;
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

    [Fact]
    public void HonuaClient_CreateWithConfigureAction_EnablesCogByDefault()
    {
        using var client = HonuaClient.Create(o =>
        {
            o.BaseAddress = BaseUri;
            o.EnableRetry = false;
        });

        Assert.NotNull(client.Cog);
    }

    [Fact]
    public void AddHonuaProcesses_InvokesConfigureCallbackExactlyOnce()
    {
        var calls = 0;
        var postCalls = 0;
        var services = new ServiceCollection();
        services.AddHonuaProcesses(o =>
        {
            calls++;
            o.BaseAddress = BaseUri;
            o.EnableRetry = false;
        });
        services.PostConfigure<HonuaProcessesClientOptions>(_ => postCalls++);

        using var provider = services.BuildServiceProvider();
        _ = provider.GetRequiredService<IOptions<HonuaProcessesClientOptions>>().Value;
        _ = provider.GetRequiredService<IOptionsMonitor<HonuaProcessesClientOptions>>().CurrentValue;
        _ = provider.GetRequiredService<IHonuaProcessesClient>();

        Assert.Equal(1, calls);
        Assert.Equal(1, postCalls);
    }

    [Fact]
    public async Task AddHonuaProcesses_PostConfigureEnablingRetry_ActivatesResiliencePipeline()
    {
        var attempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaProcesses(o =>
        {
            o.BaseAddress = BaseUri;
            o.EnableRetry = false;
            o.PrimaryHttpMessageHandlerFactory = () => new SequenceHandler(() =>
            {
                attempts++;
                return attempts == 1
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""{"links":[]}""", Encoding.UTF8, "application/json"),
                    };
            });
        });
        services.PostConfigure<HonuaProcessesClientOptions>(o =>
        {
            o.EnableRetry = true;
            o.MaxRetryAttempts = 3;
            o.Timeout = TimeSpan.FromSeconds(15);
        });

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaProcessesClient>();
        _ = await client.GetLandingPageAsync();

        Assert.Equal(2, attempts);
    }

    private sealed class SequenceHandler(Func<HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder());
    }
}
