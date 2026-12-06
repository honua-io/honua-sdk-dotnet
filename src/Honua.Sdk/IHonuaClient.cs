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

namespace Honua.Sdk;

/// <summary>Unified front-door facade over Honua layer sources and protocol clients.</summary>
public interface IHonuaClient
{
    /// <summary>Protocol-neutral source factory backing <see cref="Layer"/> and <see cref="Collection"/>.</summary>
    IHonuaSourceFactory Sources { get; }

    /// <summary>Native gRPC feature client for high-throughput queries, streaming, and edits.</summary>
    IHonuaGrpcClient Grpc { get; }

    /// <summary>Admin REST client for services, layers, connections, styles, and operations.</summary>
    IHonuaAdminClient Admin { get; }

    /// <summary>Catalog discovery client for inspecting published Honua services and collections.</summary>
    IHonuaCatalogClient Catalog { get; }

    /// <summary>OGC API Processes client for geoprocessing jobs and fluent vector/raster chains.</summary>
    IHonuaProcessesClient Processes { get; }

    /// <summary>Cloud-Optimized GeoTIFF (COG) managed tile and raster data client.</summary>
    IHonuaCogClient Cog { get; }

    /// <summary>OGC API Features client for standards-based feature collections.</summary>
    IHonuaOgcFeaturesClient OgcFeatures { get; }

    /// <summary>Real-time WebSocket feature stream client.</summary>
    IHonuaFeatureStreamClient FeatureStream => ThrowNotConfigured<IHonuaFeatureStreamClient>();

    /// <summary>Temporal history, diff, timeline, and rollback client.</summary>
    IHonuaTemporalClient Temporal => ThrowNotConfigured<IHonuaTemporalClient>();

    /// <summary>Static map image rendering client.</summary>
    IHonuaStaticMapClient StaticMap => ThrowNotConfigured<IHonuaStaticMapClient>();

    /// <summary>PrintingTools PDF and image layout export client.</summary>
    IHonuaPrintingClient Printing => ThrowNotConfigured<IHonuaPrintingClient>();

    /// <summary>Forward, reverse, suggest, and batch geocoding client.</summary>
    IHonuaGeocodingClient Geocoding => ThrowNotConfigured<IHonuaGeocodingClient>();

    /// <summary>Zarr multidimensional array client.</summary>
    IHonuaZarrClient Zarr => ThrowNotConfigured<IHonuaZarrClient>();

    /// <summary>PMTiles archive tile client.</summary>
    IHonuaPmTilesClient PmTiles => ThrowNotConfigured<IHonuaPmTilesClient>();

    /// <summary>Quantized-mesh terrain tile client.</summary>
    IHonuaTerrainClient Terrain => ThrowNotConfigured<IHonuaTerrainClient>();

    /// <summary>GeoServices MapServer client.</summary>
    IHonuaMapServerClient MapServer => ThrowNotConfigured<IHonuaMapServerClient>();

    /// <summary>GeoServices VectorTileServer client.</summary>
    IHonuaVectorTileServerClient VectorTileServer => ThrowNotConfigured<IHonuaVectorTileServerClient>();

    /// <summary>GeoServices VersionManagementServer branch versioning client.</summary>
    IHonuaVersionManagementClient VersionManagement => ThrowNotConfigured<IHonuaVersionManagementClient>();

    /// <summary>OGC WMS 1.3 map rendering client.</summary>
    IHonuaWmsClient Wms => ThrowNotConfigured<IHonuaWmsClient>();

    /// <summary>OGC WMTS 1.0 tile pyramid client.</summary>
    IHonuaWmtsClient Wmts => ThrowNotConfigured<IHonuaWmtsClient>();

    /// <summary>OGC WFS 2.0 feature client.</summary>
    IHonuaWfsClient Wfs => ThrowNotConfigured<IHonuaWfsClient>();

    /// <summary>OGC API Tiles client.</summary>
    IHonuaOgcTilesClient OgcTiles => ThrowNotConfigured<IHonuaOgcTilesClient>();

    /// <summary>GeoServices FeatureServer client.</summary>
    IHonuaFeatureServerClient FeatureServer => ThrowNotConfigured<IHonuaFeatureServerClient>();

    /// <summary>GeoServices NAServer routing client.</summary>
    IHonuaRoutingClient Routing => ThrowNotConfigured<IHonuaRoutingClient>();

    /// <summary>GeoServices ImageServer raster client.</summary>
    HonuaImageServerClient ImageServer => ThrowNotConfigured<HonuaImageServerClient>();

    /// <summary>Portal sharing REST facade client.</summary>
    IHonuaPortalClient Portal => ThrowNotConfigured<IHonuaPortalClient>();

    /// <summary>OGC API Coverages client.</summary>
    IHonuaOgcCoveragesClient Coverages => ThrowNotConfigured<IHonuaOgcCoveragesClient>();

    /// <summary>OGC WCS 2.0.1 coverage client.</summary>
    IHonuaWcsClient Wcs => ThrowNotConfigured<IHonuaWcsClient>();

    /// <summary>STAC catalog search client.</summary>
    IHonuaStacClient Stac => ThrowNotConfigured<IHonuaStacClient>();

    /// <summary>OGC API Records catalog client.</summary>
    IHonuaOgcRecordsClient OgcRecords => ThrowNotConfigured<IHonuaOgcRecordsClient>();

    /// <summary>3D Scenes catalog and access session client.</summary>
    IHonuaSceneClient Scenes => ThrowNotConfigured<IHonuaSceneClient>();

    /// <summary>Spec workspace validation, plan, and apply client.</summary>
    IHonuaSpecClient Spec => ThrowNotConfigured<IHonuaSpecClient>();

    /// <summary>Console Studio analysis reports client.</summary>
    IHonuaStudioReportsClient Studio => ThrowNotConfigured<IHonuaStudioReportsClient>();

    /// <summary>Console Share access and embed-token client.</summary>
    IHonuaConsoleShareClient ConsoleShare => ThrowNotConfigured<IHonuaConsoleShareClient>();

    /// <summary>Ergonomic server-backed geofencing and local monitor synchronization facade.</summary>
    HonuaGeofenceClient Geofencing => new(Admin);

    /// <summary>Opens a feature layer source (preferring native gRPC when registered).</summary>
    IHonuaSource Layer(string serviceId, int layerId, string? protocol = null);

    /// <summary>Opens an OGC API Features collection source.</summary>
    IHonuaSource Collection(string collectionId);

    /// <summary>Opens a feature source from an explicit protocol descriptor.</summary>
    IHonuaSource FromDescriptor(SourceDescriptor descriptor);

    private static TClient ThrowNotConfigured<TClient>()
        => throw new HonuaConfigurationException(
            $"{typeof(TClient).Name} is not configured on this {nameof(IHonuaClient)} implementation.");
}
