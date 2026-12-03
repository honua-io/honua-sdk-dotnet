// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Catalogs.Records.Extensions;
using Honua.Sdk.Catalogs.Stac.Extensions;
using Honua.Sdk.ConsoleShare.Extensions;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.Extensions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Streaming.Extensions;
using Honua.Sdk.OgcFeatures.Temporal.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.OgcFeatures.Wms.Extensions;
using Honua.Sdk.OgcFeatures.Wmts.Extensions;
using Honua.Sdk.Processes.Extensions;
using Honua.Sdk.Scenes.Extensions;
using Honua.Sdk.Spec.Extensions;
using Honua.Sdk.Studio.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Honua.Sdk;

/// <summary>Umbrella extension methods that register Honua SDK clients enabled by <see cref="HonuaSdkOptions"/>.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers every Honua SDK client enabled on the supplied <see cref="HonuaSdkOptions"/> snapshot.</summary>
    public static IServiceCollection AddHonua(
        this IServiceCollection services,
        Action<HonuaSdkOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = new HonuaSdkOptions();
        configure(snapshot);

        return RegisterModules(services, snapshot);
    }

    /// <summary>Registers Honua SDK clients configured from an <see cref="IConfigurationSection"/> with optional programmatic overrides.</summary>
    public static IServiceCollection AddHonua(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaSdkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configurationSection);

        var snapshot = new HonuaSdkOptions();
        HonuaSdkConfigurationBinder.Bind(configurationSection, snapshot);
        configure?.Invoke(snapshot);

        return RegisterModules(services, snapshot);
    }

    internal static IServiceCollection RegisterModules(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (!snapshot.AnyModuleEnabled)
        {
            throw new HonuaConfigurationException(
                "Configure at least one Honua module via AddHonua(...) before resolving clients. " +
                "Every Use* flag (UseGrpc, UseAdmin, UseGeocoding, UseOgcFeatures, UseOgcTiles, UseWfs, UseWms, UseWmts, " +
                "UseGeoServices, UseMapServer, UseVectorTileServer, UseVersionManagement, UsePortal, UseProcesses, " +
                "UseRouting, UseImageServer, UseScenes, UseSpec, UseStac, UseOgcRecords, UseStudio, UseConsoleShare, " +
                "UseCoverages, UseWcs, UseTerrain, UseCog, UseZarr, UsePmTiles, UseFeatureStream, UseTemporal, " +
                "UseStaticMap, UsePrinting, UseGeoprocessingProfile) is currently false.");
        }

        AddCoreModules(services, snapshot);
        AddGeoServicesModules(services, snapshot);
        AddDomainModules(services, snapshot);
        AddRasterAndCloudNativeModules(services, snapshot);
        services.TryAddTransient<IHonuaSourceFactory, HonuaSourceFactory>();
        services.TryAddTransient<IHonuaClient, DiHonuaClient>();

        return services;
    }

    private static void AddCoreModules(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (snapshot.UseGrpc)
        {
            services.AddHonuaGrpc(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseAdmin)
        {
            services.AddHonuaAdmin(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseGeocoding)
        {
            services.AddHonuaGeocoding(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseOgcFeatures)
        {
            services.AddHonuaOgcFeatures(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseOgcTiles)
        {
            services.AddHonuaOgcTiles(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseProcesses)
        {
            services.AddHonuaProcesses(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseWfs)
        {
            services.AddHonuaWfs(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseWms)
        {
            services.AddHonuaWms(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseWmts)
        {
            services.AddHonuaWmts(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseFeatureStream)
        {
            services.AddHonuaFeatureStream(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseTemporal)
        {
            services.AddHonuaTemporal(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }
    }

    private static void AddGeoServicesModules(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (snapshot.GeoServicesRequired)
        {
            services.AddHonuaFeatureServer(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseGeoprocessingProfile)
        {
            services.AddTransient<IHonuaFeatureGateway>(sp => new HonuaFeatureGateway(
                sp.GetServices<IHonuaFeatureQueryClient>(),
                sp.GetServices<IHonuaFeatureAttachmentClient>()));
        }

        if (snapshot.UsePortal)
        {
            services.AddHonuaPortal(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseRouting)
        {
            services.AddHonuaRouting(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseImageServer)
        {
            services.AddHonuaImageServer(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseStaticMap)
        {
            services.AddHonuaStaticMap(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UsePrinting)
        {
            services.AddHonuaPrinting(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseMapServer)
        {
            services.AddHonuaMapServer(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseVectorTileServer)
        {
            services.AddHonuaVectorTileServer(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseVersionManagement)
        {
            services.AddHonuaVersionManagement(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }
    }

    private static void AddDomainModules(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (snapshot.UseScenes)
        {
            services.AddHonuaScenes(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseSpec)
        {
            services.AddHonuaSpec(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseStac)
        {
            services.AddHonuaStac(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseOgcRecords)
        {
            services.AddHonuaOgcRecords(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseStudio)
        {
            services.AddHonuaStudio(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseConsoleShare)
        {
            services.AddHonuaConsoleShare(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }
    }

    private static void AddRasterAndCloudNativeModules(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (snapshot.UseCoverages)
        {
            services.AddHonuaCoverages(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseWcs)
        {
            services.AddHonuaWcs(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseTerrain)
        {
            services.AddHonuaTerrain(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseCog)
        {
            services.AddHonuaCog(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UseZarr)
        {
            services.AddHonuaZarr(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        if (snapshot.UsePmTiles)
        {
            services.AddHonuaPmTiles(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }
    }
}
