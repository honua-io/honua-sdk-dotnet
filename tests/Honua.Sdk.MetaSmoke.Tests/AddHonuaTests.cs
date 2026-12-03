// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.VectorTileServer;
using Honua.Sdk.GeoServices.VersionManagement;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.Processes;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Spec;
using Honua.Sdk.Studio;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.Coverages;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.OgcFeatures.Wfs;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class AddHonuaTests
{
    private static readonly Uri TestBaseAddress = new("https://localhost:5001");

    [Fact]
    public void AddHonua_WithDefaults_RegistersCoreClients()
    {
        var services = new ServiceCollection();

        services.AddHonua(o =>
        {
            o.BaseAddress = TestBaseAddress;
            // Disable retry so the resilience pipeline (whose default 30 s
            // circuit-breaker sampling duration must be at least 2× the
            // 100 s attempt timeout) doesn't need an alternate timeout for
            // a pure DI-wiring smoke test. Matches the pattern in every
            // per-package ClientOptionsTests.
            o.EnableRetry = false;
        });

        using var provider = services.BuildServiceProvider();

        // Defaults register the core native/OGC query/edit/admin/COG clients
        // (Grpc, Admin, Geocoding, OgcFeatures, Processes, Cog). WFS and Wave 2 opt-in clients stay opt-in.
        Assert.NotNull(provider.GetRequiredService<IHonuaGrpcClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaAdminClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaCatalogClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaGeocodingClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcFeaturesClient>());
        Assert.Null(provider.GetService<IHonuaOgcTilesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaProcessesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaCogClient>());
        Assert.Null(provider.GetService<IHonuaWfsClient>());
        Assert.Null(provider.GetService<IHonuaFeatureStreamClient>());
        Assert.Null(provider.GetService<IHonuaTemporalClient>());
        Assert.Null(provider.GetService<IHonuaStaticMapClient>());
        Assert.Null(provider.GetService<IHonuaPrintingClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaSourceFactory>());
        var honua = provider.GetRequiredService<IHonuaClient>();
        Assert.NotNull(honua.Cog);
    }

    [Fact]
    public void AddHonua_WithAllModulesEnabled_RegistersEverything()
    {
        var services = new ServiceCollection();

        services.AddHonua(o =>
        {
            o.BaseAddress = TestBaseAddress;
            o.EnableRetry = false;
            SetAllModules(o, ModuleToggle.Enable);
        });

        using var provider = services.BuildServiceProvider();

        AssertCoreAndInteropClientsRegistered(provider);
        AssertDomainAndWave2ClientsRegistered(provider);
    }

    [Fact]
    public void AddHonua_WithNoModulesEnabled_Throws()
    {
        var services = new ServiceCollection();

        var ex = Assert.Throws<HonuaConfigurationException>(() =>
            services.AddHonua(o =>
            {
                o.BaseAddress = TestBaseAddress;
                SetAllModules(o, ModuleToggle.Disable);
            }));

        Assert.Contains("at least one Honua module", ex.Message, StringComparison.Ordinal);
    }

    private enum ModuleToggle
    {
        Disable,
        Enable,
    }

    private static void SetAllModules(HonuaSdkOptions options, ModuleToggle toggle)
    {
        var enabled = toggle == ModuleToggle.Enable;
        options.UseGrpc = enabled;
        options.UseAdmin = enabled;
        options.UseGeocoding = enabled;
        options.UseOgcFeatures = enabled;
        options.UseOgcTiles = enabled;
        options.UseProcesses = enabled;
        options.UseWfs = enabled;
        options.UseGeoServices = enabled;
        options.UsePortal = enabled;
        options.UseRouting = enabled;
        options.UseImageServer = enabled;
        options.UseScenes = enabled;
        options.UseSpec = enabled;
        options.UseStac = enabled;
        options.UseOgcRecords = enabled;
        options.UseStudio = enabled;
        options.UseConsoleShare = enabled;
        options.UseCoverages = enabled;
        options.UseWcs = enabled;
        options.UseCog = enabled;
        options.UseFeatureStream = enabled;
        options.UseTemporal = enabled;
        options.UseStaticMap = enabled;
        options.UsePrinting = enabled;
        options.UseZarr = enabled;
        options.UsePmTiles = enabled;
        options.UseTerrain = enabled;
        options.UseMapServer = enabled;
        options.UseVectorTileServer = enabled;
        options.UseVersionManagement = enabled;
        options.UseWms = enabled;
        options.UseWmts = enabled;
        options.UseGeoprocessingProfile = enabled;
    }

    private static void AssertCoreAndInteropClientsRegistered(IServiceProvider provider)
    {
        Assert.NotNull(provider.GetRequiredService<IHonuaGrpcClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureGateway>());
        Assert.NotNull(provider.GetRequiredService<IHonuaAdminClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaCatalogClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaGeocodingClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcFeaturesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcTilesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaProcessesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWfsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureServerClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaPortalClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaRoutingClient>());
        Assert.NotNull(provider.GetRequiredService<HonuaImageServerClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaRasterDataClient>());
    }

    private static void AssertDomainAndWave2ClientsRegistered(IServiceProvider provider)
    {
        Assert.NotNull(provider.GetRequiredService<IHonuaSceneClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaSpecClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaStacClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcRecordsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaStudioReportsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaConsoleShareClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaOgcCoveragesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWcsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaCogClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureStreamClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaTemporalClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaStaticMapClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaPrintingClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaZarrClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaPmTilesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaTerrainClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaMapServerClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaVectorTileServerClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaVersionManagementClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWmsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWmtsClient>());
        var honua = provider.GetRequiredService<IHonuaClient>();
        Assert.NotNull(honua.FeatureStream);
        Assert.NotNull(honua.Temporal);
        Assert.NotNull(honua.StaticMap);
        Assert.NotNull(honua.Printing);
        Assert.NotNull(honua.Geocoding);
        Assert.NotNull(honua.Zarr);
        Assert.NotNull(honua.PmTiles);
        Assert.NotNull(honua.Terrain);
        Assert.NotNull(honua.MapServer);
        Assert.NotNull(honua.VectorTileServer);
        Assert.NotNull(honua.VersionManagement);
        Assert.NotNull(honua.Wms);
        Assert.NotNull(honua.Wmts);
    }

    [Fact]
    public void AddHonua_WithGeoprocessingProfile_PullsInGeoServicesAndGateway()
    {
        var services = new ServiceCollection();

        // A GP consumer enables only the workhorse gRPC transport plus the GP
        // profile. The profile must transparently pull in the GeoServices
        // FeatureServer client (the attachment + time/having query backend) even
        // though UseGeoServices was never set explicitly.
        services.AddHonua(o =>
        {
            o.BaseAddress = TestBaseAddress;
            o.EnableRetry = false;
            o.UseGrpc = true;
            o.UseAdmin = false;
            o.UseGeocoding = false;
            o.UseOgcFeatures = false;
            o.UseProcesses = false;
            o.UseWfs = false;
            o.UseGeoprocessingProfile = true;
        });

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<IHonuaFeatureServerClient>());
        var gateway = provider.GetRequiredService<IHonuaFeatureGateway>();

        // The gateway aggregates capabilities across providers: attachments and
        // time/having queries are reachable even though the gRPC transport exposes
        // neither, because GeoServices backs them.
        Assert.True(gateway.AttachmentCapabilities.SupportsList);
        Assert.True(gateway.AttachmentCapabilities.SupportsAdd);
        Assert.True(gateway.QueryCapabilities.SupportsTimeFilter);
        Assert.True(gateway.QueryCapabilities.SupportsHaving);
    }

    [Fact]
    public void AddHonua_WithUseImageServer_RegistersRasterClients()
    {
        var services = new ServiceCollection();

        services.AddHonua(o =>
        {
            o.BaseAddress = TestBaseAddress;
            o.EnableRetry = false;
            o.UseImageServer = true;
        });

        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<HonuaImageServerClient>());
        var raster = provider.GetRequiredService<IHonuaRasterDataClient>();
        Assert.True(raster.RasterCapabilities.SupportsWindowReads);
    }

    [Fact]
    public void AddHonua_WithDefaults_DoesNotRegisterImageServer()
    {
        var services = new ServiceCollection();

        services.AddHonua(o =>
        {
            o.BaseAddress = TestBaseAddress;
            o.EnableRetry = false;
        });

        using var provider = services.BuildServiceProvider();

        // UseImageServer defaults to false, so ImageServer raster clients are not registered
        // (while COG raster access is registered by default).
        Assert.Null(provider.GetService<HonuaImageServerClient>());
        Assert.DoesNotContain(
            provider.GetServices<IHonuaRasterDataClient>(),
            c => c.ProviderName == "honua.geoservices.imageserver");
        Assert.Contains(
            provider.GetServices<IHonuaRasterDataClient>(),
            c => c.ProviderName == "cog");
    }
}
