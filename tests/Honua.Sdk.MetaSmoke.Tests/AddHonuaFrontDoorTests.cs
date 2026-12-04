// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wfs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class AddHonuaFrontDoorTests
{
    private static readonly Uri HttpBaseAddress = new("https://honua.example:8080");
    private static readonly Uri GrpcBaseAddress = new("https://honua.example:8081");

    [Fact]
    public void AddHonua_GrpcBaseAddress_AppliesSeparatelyFromHttpBaseAddress()
    {
        var services = new ServiceCollection();

        services.AddHonua(o =>
        {
            o.BaseAddress = HttpBaseAddress;
            o.GrpcBaseAddress = GrpcBaseAddress;
            o.EnableRetry = false;
        });

        using var provider = services.BuildServiceProvider();

        var grpcOptions = provider.GetRequiredService<IOptions<HonuaGrpcClientOptions>>().Value;
        var ogcOptions = provider.GetRequiredService<IOptions<HonuaOgcFeaturesClientOptions>>().Value;

        Assert.Equal(GrpcBaseAddress, grpcOptions.BaseAddress);
        Assert.Equal(HttpBaseAddress, ogcOptions.BaseAddress);
    }

    [Fact]
    public void AddHonua_FromConfigurationSection_BindsValuesAndAllowsOverride()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Honua:BaseAddress"] = HttpBaseAddress.AbsoluteUri,
                ["Honua:GrpcBaseAddress"] = GrpcBaseAddress.AbsoluteUri,
                ["Honua:GrpcTransport"] = "native",
                ["Honua:ApiKey"] = "cfg-key",
                ["Honua:AuthenticationAudience"] = "honua-api",
                ["Honua:AuthenticationScopes:0"] = "features:read",
                ["Honua:AuthenticationScopes:1"] = "features:write",
                ["Honua:EnableRetry"] = "false",
                ["Honua:MaxRetryAttempts"] = "4",
                ["Honua:Timeout"] = "00:01:30",
                ["Honua:UseOgcTiles"] = "true",
                ["Honua:UsePortal"] = "true",
                ["Honua:UseGeoServices"] = "true",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddHonua(configuration.GetSection("Honua"), o => o.ApiKey = "override-key");

        using var provider = services.BuildServiceProvider();

        var grpcOptions = provider.GetRequiredService<IOptions<HonuaGrpcClientOptions>>().Value;
        Assert.Equal(GrpcBaseAddress, grpcOptions.BaseAddress);
        Assert.Equal(HonuaGrpcTransport.Native, grpcOptions.Transport);
        Assert.Equal("override-key", grpcOptions.ApiKey);
        Assert.Equal("honua-api", grpcOptions.AuthenticationAudience);
        Assert.Equal(["features:read", "features:write"], grpcOptions.AuthenticationScopes);
        Assert.Equal(4, grpcOptions.MaxRetryAttempts);
        Assert.Equal(TimeSpan.FromSeconds(90), grpcOptions.Timeout);
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcTilesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaPortalClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureServerClient>());
    }

    [Fact]
    public void AddHonua_FromConfigurationSection_ThrowsOnMalformedValues()
    {
        var badUriConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Honua:BaseAddress"] = "not-a-uri" })
            .Build();

        var services = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => services.AddHonua(badUriConfig.GetSection("Honua")));

        var badBoolConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Honua:BaseAddress"] = HttpBaseAddress.AbsoluteUri,
                ["Honua:UsePortal"] = "maybe",
            })
            .Build();

        Assert.Throws<HonuaConfigurationException>(() => services.AddHonua(badBoolConfig.GetSection("Honua")));
    }

    [Fact]
    public void AddHonua_RegistersKeyedFeatureAndRasterClientsWithoutCollisions()
    {
        var services = new ServiceCollection();
        services.AddHonua(o =>
        {
            o.BaseAddress = HttpBaseAddress;
            o.EnableRetry = false;
            o.UseWfs = true;
            o.UseGeoServices = true;
            o.UseImageServer = true;
            o.UseCoverages = true;
            o.UseWcs = true;
        });

        using var provider = services.BuildServiceProvider();

        Assert.Equal("grpc", provider.GetRequiredKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.Grpc).ProviderName);
        Assert.Equal("ogc-features", provider.GetRequiredKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.OgcFeatures).ProviderName);
        Assert.Equal("wfs", provider.GetRequiredKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.Wfs).ProviderName);
        Assert.Equal("geoservices-featureserver", provider.GetRequiredKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.GeoServicesFeatureService).ProviderName);
        Assert.Equal("geoservices-featureserver", provider.GetRequiredKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.GeoServicesFeatureServer).ProviderName);

        Assert.Equal("honua.ogc.coverages", provider.GetRequiredKeyedService<IHonuaRasterDataClient>(HonuaRasterProviderKeys.Coverages).ProviderName);
        Assert.Equal("honua.wcs", provider.GetRequiredKeyedService<IHonuaRasterDataClient>(HonuaRasterProviderKeys.Wcs).ProviderName);
        Assert.Equal("honua.geoservices.imageserver", provider.GetRequiredKeyedService<IHonuaRasterDataClient>(HonuaRasterProviderKeys.ImageServer).ProviderName);

        var allRasterProviders = provider.GetServices<IHonuaRasterDataClient>().Select(c => c.ProviderName).ToArray();
        Assert.Equal(4, allRasterProviders.Length);
        Assert.Contains("cog", allRasterProviders);
        Assert.Contains("honua.ogc.coverages", allRasterProviders);
        Assert.Contains("honua.wcs", allRasterProviders);
        Assert.Contains("honua.geoservices.imageserver", allRasterProviders);
    }

    [Fact]
    public void SourceFactory_CreatesLayerCollectionAndDescriptorSources()
    {
        var services = new ServiceCollection();
        services.AddHonua(o =>
        {
            o.BaseAddress = HttpBaseAddress;
            o.EnableRetry = false;
            o.UseWfs = true;
            o.UseGeoServices = true;
        });

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHonuaSourceFactory>();

        var grpcLayer = factory.Layer("parcels", 0);
        Assert.Equal("parcels/0", grpcLayer.Descriptor.Id);
        Assert.Equal(FeatureProtocolIds.Grpc, grpcLayer.Descriptor.CanonicalProtocol);
        Assert.NotNull(grpcLayer.Protocol<IHonuaGrpcClient>());

        var geoLayer = factory.Layer("parcels", 2, FeatureProtocolIds.GeoServicesFeatureService);
        Assert.Equal(FeatureProtocolIds.GeoServicesFeatureService, geoLayer.Descriptor.CanonicalProtocol);
        Assert.NotNull(geoLayer.Protocol<IHonuaFeatureServerClient>());

        var collection = factory.Collection("maui-zoning");
        Assert.Equal("maui-zoning", collection.Descriptor.Id);
        Assert.Equal(FeatureProtocolIds.OgcFeatures, collection.Descriptor.CanonicalProtocol);
        Assert.NotNull(collection.Protocol<IHonuaOgcFeaturesClient>());

        var wfsSource = factory.FromDescriptor(new SourceDescriptor
        {
            Id = "wfs-parcels",
            Protocol = FeatureProtocolIds.Wfs,
            Locator = new SourceLocator { TypeName = "honua:parcels" },
        });
        Assert.NotNull(wfsSource.Protocol<IHonuaWfsClient>());
    }

    [Fact]
    public void SourceFactory_LayerFallsBackToGeoServicesWhenGrpcDisabled()
    {
        var services = new ServiceCollection();
        services.AddHonua(o =>
        {
            o.BaseAddress = HttpBaseAddress;
            o.EnableRetry = false;
            o.UseGrpc = false;
            o.UseGeoServices = true;
        });

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHonuaSourceFactory>();

        var layer = factory.Layer("parcels", 0);
        Assert.Equal(FeatureProtocolIds.GeoServicesFeatureService, layer.Descriptor.CanonicalProtocol);
        Assert.NotNull(layer.Protocol<IHonuaFeatureServerClient>());
    }

    [Fact]
    public void SourceFactory_ReusesResolvedTransientClientWithoutRedundantAllocations()
    {
        var allocations = 0;
        var services = new ServiceCollection();
        services.AddTransient(_ =>
        {
            Interlocked.Increment(ref allocations);
            return new CountingGeoServicesClient();
        });
        services.AddKeyedTransient<IHonuaFeatureQueryClient>(
            FeatureProtocolIds.GeoServicesFeatureService,
            (sp, _) => sp.GetRequiredService<CountingGeoServicesClient>());
        services.AddKeyedTransient<IHonuaFeatureEditClient>(
            FeatureProtocolIds.GeoServicesFeatureService,
            (sp, _) => sp.GetRequiredService<CountingGeoServicesClient>());
        services.AddKeyedTransient<IHonuaFeatureDescriptorClient>(
            FeatureProtocolIds.GeoServicesFeatureService,
            (sp, _) => sp.GetRequiredService<CountingGeoServicesClient>());
        services.AddSingleton<IHonuaSourceFactory>(sp => new HonuaSourceFactory(sp));

        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHonuaSourceFactory>();

        var layer = factory.Layer("parcels", 0);
        Assert.Equal(1, allocations);
        Assert.Equal(FeatureProtocolIds.GeoServicesFeatureService, layer.Descriptor.CanonicalProtocol);
        Assert.NotNull(layer.Protocol<CountingGeoServicesClient>());

        var explicitLayer = factory.Layer("parcels", 1, FeatureProtocolIds.GeoServicesFeatureService);
        Assert.Equal(2, allocations);
        Assert.NotNull(explicitLayer.Protocol<CountingGeoServicesClient>());
    }

    private sealed class CountingGeoServicesClient :
        IHonuaFeatureQueryClient,
        IHonuaFeatureEditClient,
        IHonuaFeatureDescriptorClient
    {
        public string ProviderName => FeatureProtocolIds.GeoServicesFeatureService;

        public FeatureEditCapabilities EditCapabilities => new();

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<SourceDescriptor> GetDescriptorAsync(SourceDescriptor descriptor, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
