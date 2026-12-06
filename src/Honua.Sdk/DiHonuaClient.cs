// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.Coverages;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Geofencing;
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
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.Processes;
using Honua.Sdk.Spec;
using Honua.Sdk.Studio;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

internal sealed class DiHonuaClient(IServiceProvider serviceProvider) : IHonuaClient
{
    private readonly IServiceProvider _serviceProvider =
        serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    public IHonuaSourceFactory Sources => ResolveRequired<IHonuaSourceFactory>("AddHonua");

    public IHonuaGrpcClient Grpc => ResolveRequired<IHonuaGrpcClient>("UseGrpc / AddHonuaGrpc");

    public IHonuaAdminClient Admin => ResolveRequired<IHonuaAdminClient>("UseAdmin / AddHonuaAdmin");

    public IHonuaCatalogClient Catalog => ResolveRequired<IHonuaCatalogClient>("UseAdmin / AddHonuaCatalog");

    public IHonuaProcessesClient Processes => ResolveRequired<IHonuaProcessesClient>("UseProcesses / AddHonuaProcesses");

    public IHonuaCogClient Cog => ResolveRequired<IHonuaCogClient>("UseCog / AddCog");

    public IHonuaOgcFeaturesClient OgcFeatures => ResolveRequired<IHonuaOgcFeaturesClient>("UseOgcFeatures / AddHonuaOgcFeatures");

    public IHonuaFeatureStreamClient FeatureStream => ResolveRequired<IHonuaFeatureStreamClient>("UseFeatureStream / AddFeatureStream");

    public IHonuaTemporalClient Temporal => ResolveRequired<IHonuaTemporalClient>("UseTemporal / AddTemporal");

    public IHonuaStaticMapClient StaticMap => ResolveRequired<IHonuaStaticMapClient>("UseStaticMap / AddStaticMap");

    public IHonuaPrintingClient Printing => ResolveRequired<IHonuaPrintingClient>("UsePrinting / AddPrinting");

    public IHonuaGeocodingClient Geocoding => ResolveRequired<IHonuaGeocodingClient>("UseGeocoding / AddGeocoding");

    public IHonuaZarrClient Zarr => ResolveRequired<IHonuaZarrClient>("UseZarr / AddZarr");

    public IHonuaPmTilesClient PmTiles => ResolveRequired<IHonuaPmTilesClient>("UsePmTiles / AddPmTiles");

    public IHonuaTerrainClient Terrain => ResolveRequired<IHonuaTerrainClient>("UseTerrain / AddTerrain");

    public IHonuaMapServerClient MapServer => ResolveRequired<IHonuaMapServerClient>("UseMapServer / AddMapServer");

    public IHonuaVectorTileServerClient VectorTileServer => ResolveRequired<IHonuaVectorTileServerClient>("UseVectorTileServer / AddVectorTileServer");

    public IHonuaVersionManagementClient VersionManagement => ResolveRequired<IHonuaVersionManagementClient>("UseVersionManagement / AddVersionManagement");

    public IHonuaWmsClient Wms => ResolveRequired<IHonuaWmsClient>("UseWms / AddWms");

    public IHonuaWmtsClient Wmts => ResolveRequired<IHonuaWmtsClient>("UseWmts / AddWmts");

    public IHonuaWfsClient Wfs => ResolveRequired<IHonuaWfsClient>("UseWfs / AddWfs");

    public IHonuaOgcTilesClient OgcTiles => ResolveRequired<IHonuaOgcTilesClient>("UseOgcTiles / AddOgcTiles");

    public IHonuaFeatureServerClient FeatureServer => ResolveRequired<IHonuaFeatureServerClient>("UseGeoServices / AddGeoServicesInterop");

    public IHonuaRoutingClient Routing => ResolveRequired<IHonuaRoutingClient>("UseRouting / AddRouting");

    public HonuaImageServerClient ImageServer => ResolveRequired<HonuaImageServerClient>("UseImageServer / AddImageServer");

    public IHonuaPortalClient Portal => ResolveRequired<IHonuaPortalClient>("UsePortal / AddPortal");

    public IHonuaOgcCoveragesClient Coverages => ResolveRequired<IHonuaOgcCoveragesClient>("UseCoverages / AddCoverages");

    public IHonuaWcsClient Wcs => ResolveRequired<IHonuaWcsClient>("UseWcs / AddWcs");

    public IHonuaStacClient Stac => ResolveRequired<IHonuaStacClient>("UseStac / AddStac");

    public IHonuaOgcRecordsClient OgcRecords => ResolveRequired<IHonuaOgcRecordsClient>("UseOgcRecords / AddOgcRecords");

    public IHonuaSceneClient Scenes => ResolveRequired<IHonuaSceneClient>("UseScenes / AddScenes");

    public IHonuaSpecClient Spec => ResolveRequired<IHonuaSpecClient>("UseSpec / AddSpec");

    public IHonuaStudioReportsClient Studio => ResolveRequired<IHonuaStudioReportsClient>("UseStudio / AddStudio");

    public IHonuaConsoleShareClient ConsoleShare => ResolveRequired<IHonuaConsoleShareClient>("UseConsoleShare / AddConsoleShare");

    public HonuaGeofenceClient Geofencing => new(Admin);

    public IHonuaSource Layer(string serviceId, int layerId, string? protocol = null)
        => Sources.Layer(serviceId, layerId, protocol);

    public IHonuaSource Collection(string collectionId)
        => Sources.Collection(collectionId);

    public IHonuaSource FromDescriptor(SourceDescriptor descriptor)
        => Sources.FromDescriptor(descriptor);

    private TClient ResolveRequired<TClient>(string registrationHint)
        where TClient : class
        => _serviceProvider.GetService<TClient>()
            ?? throw new HonuaConfigurationException(
                $"{typeof(TClient).Name} is not registered. Enable {registrationHint} when configuring Honua.");
}
