// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Records.Extensions;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Extensions;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.ConsoleShare.Extensions;
using Honua.Sdk.Coverages;
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Extensions;
using Honua.Sdk.GeoServices;
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Offline;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Streaming.Extensions;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Extensions;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wms.Extensions;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.OgcFeatures.Wmts.Extensions;
using Honua.Sdk.Scenes;
using Honua.Sdk.Scenes.Extensions;
using Honua.Sdk.Spec;
using Honua.Sdk.Spec.Extensions;
using Honua.Sdk.Studio;
using Honua.Sdk.Studio.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

/// <summary>Composable builder returned by <c>AddHonuaClient(...)</c> for chaining optional SDK modules.</summary>
public interface IHonuaBuilder
{
    /// <summary>The underlying service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Shared umbrella options inherited by chained module registrations.</summary>
    HonuaSdkOptions SharedOptions => new();
}

internal sealed class HonuaBuilder(IServiceCollection services, HonuaSdkOptions sharedOptions) : IHonuaBuilder
{
    public IServiceCollection Services { get; } = services;

    public HonuaSdkOptions SharedOptions { get; } = sharedOptions;
}

/// <summary>Fluent module registration extensions on <see cref="IHonuaBuilder"/>.</summary>
public static class HonuaBuilderExtensions
{
    /// <summary>Registers the Honua Cloud-Optimized GeoTIFF (COG) client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddCog(this IHonuaBuilder builder, Action<HonuaCogClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaCog(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua 3D Scenes client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddScenes(this IHonuaBuilder builder, Action<HonuaSceneClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaScenes(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers GeoServices FeatureServer interoperability client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddGeoServicesInterop(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaFeatureServer(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua OGC API Tiles client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddOgcTiles(this IHonuaBuilder builder, Action<HonuaOgcFeaturesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaOgcTiles(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua GeoServices NAServer routing client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddRouting(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaRouting(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua GeoServices ImageServer raster client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddImageServer(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaImageServer(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua <c>/sharing/rest</c> Portal facade client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddPortal(this IHonuaBuilder builder, Action<HonuaPortalClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaPortal(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua Spec workspace client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddSpec(this IHonuaBuilder builder, Action<HonuaSpecClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaSpec(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua Console Studio clients inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddStudio(this IHonuaBuilder builder, Action<HonuaStudioClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaStudio(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua Console Share clients inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddConsoleShare(this IHonuaBuilder builder, Action<HonuaConsoleShareClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaConsoleShare(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua OGC API Coverages client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddCoverages(this IHonuaBuilder builder, Action<HonuaCoveragesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaCoverages(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua WCS 2.0.1 coverage client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddWcs(this IHonuaBuilder builder, Action<HonuaWcsClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaWcs(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua STAC catalog client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddStac(this IHonuaBuilder builder, Action<HonuaStacClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaStac(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua OGC API Records client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddOgcRecords(this IHonuaBuilder builder, Action<HonuaOgcRecordsClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaOgcRecords(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua real-time WebSocket feature stream client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddFeatureStream(this IHonuaBuilder builder, Action<HonuaFeatureStreamClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaFeatureStream(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua temporal history client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddTemporal(this IHonuaBuilder builder, Action<HonuaTemporalClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaTemporal(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua StaticMap rendering client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddStaticMap(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaStaticMap(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua PrintingTools layout export client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddPrinting(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaPrinting(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua Zarr multidimensional array client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddZarr(this IHonuaBuilder builder, Action<HonuaZarrClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaZarr(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua PMTiles archive client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddPmTiles(this IHonuaBuilder builder, Action<HonuaPmTilesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaPmTiles(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua quantized-mesh terrain client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddTerrain(this IHonuaBuilder builder, Action<HonuaTerrainClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaTerrain(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua GeoServices MapServer client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddMapServer(this IHonuaBuilder builder, Action<HonuaMapServerClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaMapServer(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua GeoServices VectorTileServer client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddVectorTileServer(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaVectorTileServer(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua GeoServices VersionManagementServer client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddVersionManagement(this IHonuaBuilder builder, Action<HonuaGeoServicesClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaVersionManagement(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua OGC WFS 2.0 client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddWfs(this IHonuaBuilder builder, Action<HonuaWfsClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaWfs(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua OGC WMS 1.3 client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddWms(this IHonuaBuilder builder, Action<HonuaWmsClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaWms(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua OGC WMTS 1.0 client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddWmts(this IHonuaBuilder builder, Action<HonuaWmtsClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaWmts(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the Honua geocoding client inheriting shared connection and auth settings.</summary>
    public static IHonuaBuilder AddGeocoding(this IHonuaBuilder builder, Action<HonuaAdminClientOptions>? configure = null)
        => Apply(builder, (s, o) => s.AddHonuaGeocoding(opts => { HonuaSdkOptionsApplier.Apply(opts, o); configure?.Invoke(opts); }));

    /// <summary>Registers the provider-neutral Honua offline sync engine and runner.</summary>
    public static IHonuaBuilder AddOffline(this IHonuaBuilder builder, OfflineSyncEngineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddHonuaOffline(options);
        return builder;
    }

    private static IHonuaBuilder Apply(IHonuaBuilder builder, Action<IServiceCollection, HonuaSdkOptions> register)
    {
        ArgumentNullException.ThrowIfNull(builder);
        register(builder.Services, builder.SharedOptions);
        return builder;
    }
}
