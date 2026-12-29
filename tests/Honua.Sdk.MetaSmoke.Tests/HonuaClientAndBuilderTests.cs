// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.VectorTileServer;
using Honua.Sdk.GeoServices.VersionManagement;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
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
    public void Layer_UsesTheServiceAddressFromPublication()
    {
        using var client = HonuaClient.Create(BaseUri, options => options.UseGeoServices = true);
        var path = Path.Join(AppContext.BaseDirectory, "Fixtures", "sdk-contract", "behavior.v1.json");
        using var fixture = JsonDocument.Parse(File.ReadAllText(path));
        var identity = fixture.RootElement.GetProperty("identity");
        var layers = identity.GetProperty("services").EnumerateArray()
            .Select(name => new PublishedLayerSummary
            {
                ServiceName = name.GetString()!,
                StorageLayerId = identity.GetProperty("storageId").GetInt32(),
                ServiceLayerIndex = identity.GetProperty("serviceLayerIndex").GetInt32()
            });

        Assert.All(layers, layer =>
        {
            var source = client.Layer(layer);
            Assert.Equal(layer.ServiceName, source.Descriptor.Locator.ServiceId);
            Assert.Equal(layer.ServiceLayerIndex, source.Descriptor.Locator.LayerId);
            Assert.NotEqual(layer.StorageLayerId, source.Descriptor.Locator.LayerId);
            var rest = client.Sources.Layer(layer, FeatureProtocolIds.GeoServicesFeatureService);
            Assert.Equal(FeatureProtocolIds.GeoServicesFeatureService, rest.Descriptor.Protocol);
            Assert.Equal(source.Descriptor.Id, rest.Descriptor.Id);
        });
    }

    [Theory]
    [InlineData("parks", null)]
    [InlineData("parks", -1)]
    [InlineData("", 0)]
    public void Layer_RequiresAResolvedServiceAddress(string serviceName, int? index)
    {
        using var client = HonuaClient.Create(BaseUri);
        var layer = new PublishedLayerSummary { ServiceName = serviceName, StorageLayerId = 37, ServiceLayerIndex = index };

        var error = Assert.Throws<ArgumentException>(() => client.Layer(layer));

        Assert.Contains("ServiceLayerIndex", error.Message);
    }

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
        Assert.NotNull(client.FeatureStream);
        Assert.NotNull(client.Temporal);
        Assert.NotNull(client.StaticMap);
        Assert.NotNull(client.Printing);
        Assert.NotNull(client.Geocoding);
        Assert.NotNull(client.Zarr);
        Assert.NotNull(client.PmTiles);
        Assert.NotNull(client.Terrain);
        Assert.NotNull(client.MapServer);
        Assert.NotNull(client.VectorTileServer);
        Assert.NotNull(client.VersionManagement);
        Assert.NotNull(client.Wms);
        Assert.NotNull(client.Wmts);
        Assert.NotNull(client.Wfs);
        Assert.NotNull(client.OgcTiles);
        Assert.NotNull(client.FeatureServer);
        Assert.NotNull(client.Routing);
        Assert.NotNull(client.ImageServer);
        Assert.NotNull(client.Portal);
        Assert.NotNull(client.Coverages);
        Assert.NotNull(client.Wcs);
        Assert.NotNull(client.Stac);
        Assert.NotNull(client.OgcRecords);
        Assert.NotNull(client.Scenes);
        Assert.NotNull(client.Spec);
        Assert.NotNull(client.ConsoleShare);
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

    [Fact]
    public void Wave25BuilderAndRootDiOverloads_RegisterAllClients()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Honua:BaseAddress"] = BaseUri.AbsoluteUri,
                ["Honua:ApiKey"] = "wave25-key",
                ["Honua:EnableRetry"] = "false",
            })
            .Build();
        var section = config.GetSection("Honua");

        var builderServices = new ServiceCollection();
        builderServices.AddHonuaClient(BaseUri, o => { o.ApiKey = "wave25-key"; o.EnableRetry = false; })
            .AddZarr()
            .AddPmTiles()
            .AddTerrain()
            .AddMapServer()
            .AddVectorTileServer()
            .AddVersionManagement()
            .AddWfs()
            .AddWms()
            .AddWmts()
            .AddGeocoding();

        using (var provider = builderServices.BuildServiceProvider())
        {
            var honua = provider.GetRequiredService<IHonuaClient>();
            Assert.NotNull(honua.Zarr);
            Assert.NotNull(honua.PmTiles);
            Assert.NotNull(honua.Terrain);
            Assert.NotNull(honua.MapServer);
            Assert.NotNull(honua.VectorTileServer);
            Assert.NotNull(honua.VersionManagement);
            Assert.NotNull(honua.Wfs);
            Assert.NotNull(honua.Wms);
            Assert.NotNull(honua.Wmts);
            Assert.NotNull(honua.Geocoding);
        }

        var rootServices = new ServiceCollection();
        rootServices.AddHonuaZarr(section);
        rootServices.AddHonuaPmTiles(section);
        rootServices.AddHonuaTerrain(section);
        rootServices.AddHonuaMapServer(section);
        rootServices.AddHonuaVectorTileServer(section);
        rootServices.AddHonuaVersionManagement(section);
        rootServices.AddHonuaWms(section);
        rootServices.AddHonuaWmts(section);

        using var rootProvider = rootServices.BuildServiceProvider();
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaZarrClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaPmTilesClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaTerrainClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaMapServerClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaVectorTileServerClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaVersionManagementClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaWmsClient>());
        Assert.NotNull(rootProvider.GetRequiredService<IHonuaWmtsClient>());
    }

    [Fact]
    public void RootConfigurationOverloads_BindProtocolSpecificOptions()
    {
        var section = BuildProtocolConfigSection();
        var services = new ServiceCollection();
        services.AddHonuaWms(section);
        services.AddHonuaWmts(section);
        services.AddHonuaPmTiles(section);
        services.AddHonuaZarr(section);
        services.AddHonuaTerrain(section);
        services.AddHonuaMapServer(section);
        services.AddHonuaStaticMap(section);
        services.AddHonuaPrinting(section);

        using var provider = services.BuildServiceProvider();
        AssertOgcAndCloudNativeOptions(provider);
        AssertGeoServicesOptions(provider);
    }

    private static IConfigurationSection BuildProtocolConfigSection()
        => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Honua:BaseAddress"] = BaseUri.AbsoluteUri,
                ["Honua:EnableRetry"] = "false",
                ["Honua:DefaultVersion"] = "1.1.1",
                ["Honua:EndpointPathTemplate"] = "/custom/services/{serviceId}/ows",
                ["Honua:MaxImageBytes"] = "2097152",
                ["Honua:MaxMetadataBytes"] = "1048576",
                ["Honua:MaxTileBytes"] = "4194304",
                ["Honua:MaxCapabilitiesBytes"] = "524288",
                ["Honua:PmTilesApiPath"] = "/custom/pmtiles",
                ["Honua:MaxDirectoryBytes"] = "131072",
                ["Honua:MaxLeafDirectoryDepth"] = "6",
                ["Honua:MaxChunkBytes"] = "8388608",
                ["Honua:StaticMapMaxResponseBytes"] = "3145728",
                ["Honua:PrintingServiceId"] = "Custom/Print",
                ["Honua:PrintingMaxResponseBytes"] = "6291456",
            })
            .Build()
            .GetSection("Honua");

    private static void AssertOgcAndCloudNativeOptions(IServiceProvider provider)
    {
        var wms = provider.GetRequiredService<IOptions<HonuaWmsClientOptions>>().Value;
        Assert.Equal("1.1.1", wms.DefaultVersion);
        Assert.Equal("/custom/services/{serviceId}/ows", wms.EndpointPathTemplate);
        Assert.Equal(2_097_152L, wms.MaxImageBytes);
        Assert.Equal(1_048_576L, wms.MaxMetadataBytes);

        var wmts = provider.GetRequiredService<IOptions<HonuaWmtsClientOptions>>().Value;
        Assert.Equal("/custom/services/{serviceId}/ows", wmts.EndpointPathTemplate);
        Assert.Equal(4_194_304L, wmts.MaxTileBytes);
        Assert.Equal(524_288L, wmts.MaxCapabilitiesBytes);

        var pmTiles = provider.GetRequiredService<IOptions<HonuaPmTilesClientOptions>>().Value;
        Assert.Equal("/custom/pmtiles", pmTiles.PmTilesApiPath);
        Assert.Equal(131_072, pmTiles.MaxDirectoryBytes);
        Assert.Equal(4_194_304, pmTiles.MaxTileBytes);
        Assert.Equal(6, pmTiles.MaxLeafDirectoryDepth);

        var zarr = provider.GetRequiredService<IOptions<HonuaZarrClientOptions>>().Value;
        Assert.Equal(1_048_576, zarr.MaxMetadataBytes);
        Assert.Equal(8_388_608, zarr.MaxChunkBytes);
    }

    private static void AssertGeoServicesOptions(IServiceProvider provider)
    {
        Assert.Equal(4_194_304L, provider.GetRequiredService<IOptions<HonuaTerrainClientOptions>>().Value.MaxTileBytes);
        Assert.Equal(2_097_152L, provider.GetRequiredService<IOptions<HonuaMapServerClientOptions>>().Value.MaxImageBytes);

        var monitor = provider.GetRequiredService<IOptionsMonitor<Honua.Sdk.GeoServices.HonuaGeoServicesClientOptions>>();
        Assert.Equal(3_145_728L, monitor.Get("Honua.Sdk.GeoServices.StaticMap").StaticMapMaxResponseBytes);
        var printing = monitor.Get("Honua.Sdk.GeoServices.Printing");
        Assert.Equal("Custom/Print", printing.PrintingServiceId);
        Assert.Equal(6_291_456L, printing.PrintingMaxResponseBytes);
    }

    [Fact]
    public async Task HonuaClient_ConnectAsync_NormalizesServiceUrlAndProbesServer()
    {
        var requestedPaths = new List<string>();
        await using var client = await HonuaClient.ConnectAsync(
            new Uri("https://honua.example.com/gis/rest/services/parcels/FeatureServer/0"),
            o =>
            {
                o.EnableRetry = false;
                o.PrimaryHttpMessageHandlerFactory = () => new PathDispatchHandler(req =>
                {
                    requestedPaths.Add(req.RequestUri?.AbsolutePath ?? string.Empty);
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """{"success":true,"data":{"metadataApiVersions":["honua.io/v1alpha1"],"resourceKinds":["Layer"]}}""",
                            Encoding.UTF8,
                            "application/json"),
                    };
                });
            });

        Assert.Equal(new Uri("https://honua.example.com/gis/"), client.BaseAddress);
        Assert.Contains("/gis/api/v1/admin/capabilities", requestedPaths);
    }

    [Fact]
    public async Task HonuaClient_ConnectAsync_PreservesPrefixInOgcDiscoveryFallback()
    {
        var requestedPaths = new List<string>();
        await using var client = await HonuaClient.ConnectAsync(
            new Uri("https://honua.example.com/gis/rest/services/parcels/FeatureServer/0"),
            o =>
            {
                o.EnableRetry = false;
                o.UseAdmin = false;
                o.PrimaryHttpMessageHandlerFactory = () => new PathDispatchHandler(req =>
                {
                    requestedPaths.Add(req.RequestUri?.AbsolutePath ?? string.Empty);
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """{"title":"Honua OGC","links":[]}""",
                            Encoding.UTF8,
                            "application/json"),
                    };
                });
            });

        Assert.Equal(new Uri("https://honua.example.com/gis/"), client.BaseAddress);
        Assert.Contains("/gis/ogc/features", requestedPaths);
    }

    [Fact]
    public async Task DiHonuaClient_FeatureStream_ReusesSingletonAcrossResolutions()
    {
        var services = new ServiceCollection();
        services.AddHonuaClient(BaseUri, o => o.EnableRetry = false).AddFeatureStream();

        IHonuaFeatureStreamClient stream;
        await using (var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }))
        {
            var firstClient = provider.GetRequiredService<IHonuaClient>();
            var secondClient = provider.GetRequiredService<IHonuaClient>();
            stream = firstClient.FeatureStream;
            Assert.Same(stream, secondClient.FeatureStream);
        }

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            stream.ConnectAsync(new FeatureStreamConnectRequest()));
    }

    [Fact]
    public void DiHonuaClient_Geofencing_CachesInstance()
    {
        var services = new ServiceCollection();
        services.AddHonuaClient(BaseUri);

        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<IHonuaClient>();
        Assert.Same(client.Geofencing, client.Geofencing);
    }

    private sealed class PathDispatchHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class SequenceHandler(Func<HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder());
    }
}
