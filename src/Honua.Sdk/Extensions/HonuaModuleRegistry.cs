// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Catalogs.Records.Extensions;
using Honua.Sdk.Catalogs.Stac.Extensions;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.ConsoleShare.Extensions;
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Streaming.Extensions;
using Honua.Sdk.OgcFeatures.Temporal.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.OgcFeatures.Wms.Extensions;
using Honua.Sdk.OgcFeatures.Wmts.Extensions;
using Honua.Sdk.Processes.Extensions;
using Honua.Sdk.Scenes.Extensions;
using Honua.Sdk.Spec.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Extensions;

internal sealed class HonuaModuleDescriptor
{
    public required string FlagName { get; init; }
    public required Func<HonuaSdkOptions, bool> IsEnabled { get; init; }
    public required Action<HonuaSdkOptions, bool> SetEnabled { get; init; }
    public required Action<IServiceCollection, HonuaSdkOptions> Register { get; init; }
    public bool EnableInFacadeDefaults { get; init; }
}

internal static class HonuaModuleRegistry
{
    internal static IReadOnlyList<HonuaModuleDescriptor> All { get; } =
    [
        .. CreateCorePlatformModules(),
        .. CreateOgcAndStreamModules(),
        .. CreateGeoServicesCoreModules(),
        .. CreateGeoServicesExtendedModules(),
        .. CreateDomainModules(),
        .. CreateRasterAndCloudNativeModules(),
    ];

    internal static bool RegisterEnabled(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        var registeredAny = false;
        foreach (var module in All)
        {
            if (!module.IsEnabled(snapshot))
            {
                continue;
            }

            registeredAny = true;
            module.Register(services, snapshot);
        }

        return registeredAny;
    }

    internal static void EnableFacadeDefaults(HonuaSdkOptions options)
    {
        foreach (var module in All)
        {
            if (module.EnableInFacadeDefaults)
            {
                module.SetEnabled(options, true);
            }
        }
    }

    internal static void BindFlags(IConfigurationSection section, HonuaSdkOptions options)
    {
        foreach (var module in All)
        {
            HonuaOptionsRegistration.TryReadBool(section, module.FlagName, value => module.SetEnabled(options, value));
        }
    }

    internal static string FormatAllFlagNames()
        => string.Join(", ", All.Select(static module => module.FlagName));

    private static HonuaModuleDescriptor[] CreateCorePlatformModules() =>
    [
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseGrpc),
            IsEnabled = static o => o.UseGrpc,
            SetEnabled = static (o, v) => o.UseGrpc = v,
            Register = static (s, o) => s.AddHonuaGrpc(x => HonuaSdkOptionsApplier.Apply(x, o)),
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseAdmin),
            IsEnabled = static o => o.UseAdmin,
            SetEnabled = static (o, v) => o.UseAdmin = v,
            Register = static (s, o) => s.AddHonuaAdmin(x => HonuaSdkOptionsApplier.Apply(x, o)),
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseGeocoding),
            IsEnabled = static o => o.UseGeocoding,
            SetEnabled = static (o, v) => o.UseGeocoding = v,
            Register = static (s, o) => s.AddHonuaGeocoding(x => HonuaSdkOptionsApplier.Apply(x, o)),
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseOgcFeatures),
            IsEnabled = static o => o.UseOgcFeatures,
            SetEnabled = static (o, v) => o.UseOgcFeatures = v,
            Register = static (s, o) => s.AddHonuaOgcFeatures(x => HonuaSdkOptionsApplier.Apply(x, o)),
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseOgcTiles),
            IsEnabled = static o => o.UseOgcTiles,
            SetEnabled = static (o, v) => o.UseOgcTiles = v,
            Register = static (s, o) => s.AddHonuaOgcTiles(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseProcesses),
            IsEnabled = static o => o.UseProcesses,
            SetEnabled = static (o, v) => o.UseProcesses = v,
            Register = static (s, o) => s.AddHonuaProcesses(x => HonuaSdkOptionsApplier.Apply(x, o)),
        },
    ];

    private static HonuaModuleDescriptor[] CreateOgcAndStreamModules() =>
    [
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseWfs),
            IsEnabled = static o => o.UseWfs,
            SetEnabled = static (o, v) => o.UseWfs = v,
            Register = static (s, o) => s.AddHonuaWfs(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseWms),
            IsEnabled = static o => o.UseWms,
            SetEnabled = static (o, v) => o.UseWms = v,
            Register = static (s, o) => s.AddHonuaWms(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseWmts),
            IsEnabled = static o => o.UseWmts,
            SetEnabled = static (o, v) => o.UseWmts = v,
            Register = static (s, o) => s.AddHonuaWmts(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseFeatureStream),
            IsEnabled = static o => o.UseFeatureStream,
            SetEnabled = static (o, v) => o.UseFeatureStream = v,
            Register = static (s, o) => s.AddHonuaFeatureStream(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseTemporal),
            IsEnabled = static o => o.UseTemporal,
            SetEnabled = static (o, v) => o.UseTemporal = v,
            Register = static (s, o) => s.AddHonuaTemporal(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
    ];

    private static HonuaModuleDescriptor[] CreateGeoServicesCoreModules() =>
    [
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseGeoServices),
            IsEnabled = static o => o.UseGeoServices,
            SetEnabled = static (o, v) => o.UseGeoServices = v,
            Register = static (s, o) => s.AddHonuaFeatureServer(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseGeoprocessingProfile),
            IsEnabled = static o => o.UseGeoprocessingProfile,
            SetEnabled = static (o, v) => o.UseGeoprocessingProfile = v,
            Register = RegisterGeoprocessingProfile,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UsePortal),
            IsEnabled = static o => o.UsePortal,
            SetEnabled = static (o, v) => o.UsePortal = v,
            Register = static (s, o) => s.AddHonuaPortal(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseRouting),
            IsEnabled = static o => o.UseRouting,
            SetEnabled = static (o, v) => o.UseRouting = v,
            Register = static (s, o) => s.AddHonuaRouting(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseImageServer),
            IsEnabled = static o => o.UseImageServer,
            SetEnabled = static (o, v) => o.UseImageServer = v,
            Register = static (s, o) => s.AddHonuaImageServer(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
    ];

    private static HonuaModuleDescriptor[] CreateGeoServicesExtendedModules() =>
    [
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseStaticMap),
            IsEnabled = static o => o.UseStaticMap,
            SetEnabled = static (o, v) => o.UseStaticMap = v,
            Register = static (s, o) => s.AddHonuaStaticMap(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UsePrinting),
            IsEnabled = static o => o.UsePrinting,
            SetEnabled = static (o, v) => o.UsePrinting = v,
            Register = static (s, o) => s.AddHonuaPrinting(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseMapServer),
            IsEnabled = static o => o.UseMapServer,
            SetEnabled = static (o, v) => o.UseMapServer = v,
            Register = static (s, o) => s.AddHonuaMapServer(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseVectorTileServer),
            IsEnabled = static o => o.UseVectorTileServer,
            SetEnabled = static (o, v) => o.UseVectorTileServer = v,
            Register = static (s, o) => s.AddHonuaVectorTileServer(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseVersionManagement),
            IsEnabled = static o => o.UseVersionManagement,
            SetEnabled = static (o, v) => o.UseVersionManagement = v,
            Register = static (s, o) => s.AddHonuaVersionManagement(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
    ];

    private static HonuaModuleDescriptor[] CreateDomainModules() =>
    [
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseScenes),
            IsEnabled = static o => o.UseScenes,
            SetEnabled = static (o, v) => o.UseScenes = v,
            Register = static (s, o) => s.AddHonuaScenes(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseSpec),
            IsEnabled = static o => o.UseSpec,
            SetEnabled = static (o, v) => o.UseSpec = v,
            Register = static (s, o) => s.AddHonuaSpec(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseStac),
            IsEnabled = static o => o.UseStac,
            SetEnabled = static (o, v) => o.UseStac = v,
            Register = static (s, o) => s.AddHonuaStac(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseOgcRecords),
            IsEnabled = static o => o.UseOgcRecords,
            SetEnabled = static (o, v) => o.UseOgcRecords = v,
            Register = static (s, o) => s.AddHonuaOgcRecords(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseConsoleShare),
            IsEnabled = static o => o.UseConsoleShare,
            SetEnabled = static (o, v) => o.UseConsoleShare = v,
            Register = static (s, o) => s.AddHonuaConsoleShare(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
    ];

    private static HonuaModuleDescriptor[] CreateRasterAndCloudNativeModules() =>
    [
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseCoverages),
            IsEnabled = static o => o.UseCoverages,
            SetEnabled = static (o, v) => o.UseCoverages = v,
            Register = static (s, o) => s.AddHonuaCoverages(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseWcs),
            IsEnabled = static o => o.UseWcs,
            SetEnabled = static (o, v) => o.UseWcs = v,
            Register = static (s, o) => s.AddHonuaWcs(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseTerrain),
            IsEnabled = static o => o.UseTerrain,
            SetEnabled = static (o, v) => o.UseTerrain = v,
            Register = static (s, o) => s.AddHonuaTerrain(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseCog),
            IsEnabled = static o => o.UseCog,
            SetEnabled = static (o, v) => o.UseCog = v,
            Register = static (s, o) => s.AddHonuaCog(x => HonuaSdkOptionsApplier.Apply(x, o)),
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UseZarr),
            IsEnabled = static o => o.UseZarr,
            SetEnabled = static (o, v) => o.UseZarr = v,
            Register = static (s, o) => s.AddHonuaZarr(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
        new()
        {
            FlagName = nameof(HonuaSdkOptions.UsePmTiles),
            IsEnabled = static o => o.UsePmTiles,
            SetEnabled = static (o, v) => o.UsePmTiles = v,
            Register = static (s, o) => s.AddHonuaPmTiles(x => HonuaSdkOptionsApplier.Apply(x, o)),
            EnableInFacadeDefaults = true,
        },
    ];

    private static void RegisterGeoprocessingProfile(IServiceCollection services, HonuaSdkOptions snapshot)
    {
        if (!snapshot.UseGeoServices)
        {
            services.AddHonuaFeatureServer(options => HonuaSdkOptionsApplier.Apply(options, snapshot));
        }

        services.AddTransient<IHonuaFeatureGateway>(static sp => new HonuaFeatureGateway(
            sp.GetServices<IHonuaFeatureQueryClient>(),
            sp.GetServices<IHonuaFeatureAttachmentClient>()));
    }
}
