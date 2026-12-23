// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.Coverages;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Tasks;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.GeometryServer;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.Routing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.VectorTileServer;
using Honua.Sdk.GeoServices.VersionManagement;
using Honua.Sdk.Offline;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.Styles;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.Processes;
using Honua.Sdk.Scenes;
using Honua.Sdk.Spec;
using Honua.Sdk.Spec.Models;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

/// <summary>One representative call per REST client, grouped by how a server answers it.</summary>
internal static class RestClientCalls
{
    private static readonly SpecDocumentRequest Spec = new() { GrammarVersion = "1", ProcessFamilyVersion = "1" };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Json = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["Admin"] = host => host.Client<HonuaAdminClient>().GetVersionAsync(),
        ["Catalog"] = host => host.Client<HonuaCatalogClient>().ListServicesAsync(),
        ["ConsoleShare"] = host => host.Client<HonuaConsoleShareClient>().GetShareAsync("share"),
        ["ConsoleShareExport"] = host => host.Client<HonuaConsoleShareExportClient>().GetTrafficSummaryAsync(),
        ["ConsoleShareOpenData"] = host => host.Client<HonuaConsoleShareOpenDataClient>().GetPageAsync("item"),
        ["Coverages"] = host => host.Client<HonuaOgcCoveragesClient>().GetLandingPageAsync(),
        ["FormPackage"] = host => new FormPackageClient(host.HttpClient).DownloadAsync("inspections", "tree"),
        ["Maps"] = host => host.Client<HonuaOgcMapsClient>().GetLandingPageAsync(),
        ["Mcp"] = host => host.Client<HonuaMcpClient>().ListToolsAsync(),
        ["OData"] = host => host.Client<HonuaODataClient>().GetServiceDocumentAsync(),
        ["OgcFeatures"] = host => host.Client<HonuaOgcFeaturesClient>().GetLandingPageAsync(),
        ["Processes"] = host => host.Client<HonuaProcessesClient>().ListProcessesAsync(),
        ["Records"] = host => host.Client<HonuaOgcRecordsClient>().GetLandingPageAsync(),
        ["Scenes"] = host => host.Client<HonuaSceneClient>().ListSceneCatalogAsync(),
        ["Spec"] = host => host.Client<HonuaSpecClient>().PlanAsync(Spec),
        ["Stac"] = host => host.Client<HonuaStacClient>().GetLandingPageAsync(),
        ["Styles"] = host => host.Client<HonuaOgcStylesClient>().ListStylesAsync(),
        ["Temporal"] = host => host.Client<HonuaTemporalClient>().GetCapabilitiesAsync("parcels", 0),
        ["Terrain"] = host => host.Client<HonuaTerrainClient>().GetTerrainRgbMetadataAsync("dem"),
        ["Tiles"] = host => host.Client<HonuaOgcTilesClient>().ListCollectionTilesetsAsync("parcels"),
        ["WorkTask"] = host => host.Client<WorkTaskClient>().GetActorSessionAsync(),
        ["Zarr"] = host => host.Client<HonuaZarrClient>().GetMetadataAsync(new Uri(RestClientHost.BaseAddress, "store")),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> GeoServices = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["FeatureServer"] = host => host.Client<HonuaFeatureServerClient>().GetLayerInfoAsync("parcels", 0),
        ["FeatureServerQuery"] = host => host.Client<HonuaFeatureServerClient>().QueryAsync("parcels", 0, new FeatureServerQueryParams { Where = "1=1" }),
        ["Geocoding"] = host => host.Client<HonuaGeocodingClient>().ForwardGeocodeAsync("1 Main Street"),
        ["GeometryServer"] = host => host.Client<HonuaGeometryServerClient>().LengthsAsync(
            new LengthsRequest { Polylines = [JsonSerializer.SerializeToElement(new { paths = Array.Empty<int>() })], SpatialReference = 4326 }),
        ["ImageServer"] = host => host.Client<HonuaImageServerClient>().GetServiceMetadataAsync("imagery"),
        ["MapServer"] = host => host.Client<HonuaMapServerClient>().GetServiceInfoAsync("basemap"),
        ["Portal"] = host => host.Client<HonuaPortalClient>().GetInfoAsync(),
        ["Printing"] = host => host.Client<HonuaPrintingClient>().GetServiceInfoAsync(),
        ["ReplicaSync"] = host => host.Client<ReplicaSyncClient>().CreateReplicaAsync("parcels", "field"),
        ["Routing"] = host => host.Client<HonuaRoutingClient>().GetServiceAreaAsync(
            new RoutingLocation { Coordinate = new RoutingCoordinate(-157.8, 21.3) }, TimeSpan.FromMinutes(5)),
        ["VectorTileServer"] = host => host.Client<HonuaVectorTileServerClient>().GetServiceMetadataAsync("basemap"),
        ["VersionManagement"] = host => host.Client<HonuaVersionManagementClient>().GetServiceInfoAsync("parcels"),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Ows = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["Wcs"] = host => host.Client<HonuaWcsClient>().GetCapabilitiesAsync("dem"),
        ["Wfs"] = host => host.Client<HonuaWfsClient>().GetCapabilitiesAsync(),
        ["Wms"] = host => host.Client<HonuaWmsClient>().GetCapabilitiesAsync("basemap"),
        ["Wmts"] = host => host.Client<HonuaWmtsClient>().GetCapabilitiesAsync("basemap"),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Binary = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["CogTile"] = host => host.Client<HonuaCogClient>().GetTileAsync(1, new CogTileRequest { Z = 0, X = 0, Y = 0 }),
        ["PmTiles"] = host => host.Client<HonuaPmTilesClient>().GetHeaderAsync(new Uri(RestClientHost.BaseAddress, "tiles.pmtiles")),
        ["StaticMap"] = host => host.Client<HonuaStaticMapClient>().GetMapAsync(new StaticMapRequest { ServiceId = "basemap", Center = new StaticMapCenter(0, 0, 1) }),
        ["TerrainTile"] = host => host.Client<HonuaTerrainClient>().GetTerrainRgbTileAsync("dem", new TerrainTileRequest(0, 0, 0)),
        ["VectorTile"] = host => host.Client<HonuaOgcTilesClient>().GetTileAsync("parcels", "WebMercatorQuad", 0, 0, 0),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Writes = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["Admin"] = host => host.Client<HonuaAdminClient>().CreateRoleAsync(new CreateRoleRequest { Name = "editor" }),
        ["ConsoleShare"] = host => host.Client<HonuaConsoleShareClient>().CreatePublicLinkAsync("share", new HonuaPublicLinkRequest()),
        ["FeatureServer"] = host => host.Client<HonuaFeatureServerClient>().ApplyEditsAsync("parcels", 0, new FeatureServerEditRequest { Deletes = [1] }),
        ["OgcFeatures"] = host => host.Client<HonuaOgcFeaturesClient>().CreateItemAsync("parcels", new OgcFeature()),
        ["ReplicaSync"] = host => host.Client<ReplicaSyncClient>().CreateReplicaAsync("parcels", "field"),
        ["Spec"] = host => host.Client<HonuaSpecClient>().CancelAsync("token"),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Reads =
        Json.Concat(GeoServices).Concat(Ows).Concat(Binary).ToDictionary();
}
