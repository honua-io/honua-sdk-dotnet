// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Console.Share;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Scenes;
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
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.SensorThings;
using Honua.Sdk.OgcFeatures.Styles;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Temporal.Models;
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
        ["Admin"] = host => host.Client<HonuaAdminClient>().GetVersionAsync(cancellationToken: host.Caller),
        ["Catalog"] = host => host.Client<HonuaCatalogClient>().ListServicesAsync(cancellationToken: host.Caller),
        ["ConsoleShare"] = host => host.Client<HonuaConsoleShareClient>().GetShareAsync("share", cancellationToken: host.Caller),
        ["ConsoleShareExport"] = host => host.Client<HonuaConsoleShareExportClient>().GetTrafficSummaryAsync(cancellationToken: host.Caller),
        ["ConsoleShareOpenData"] = host => host.Client<HonuaConsoleShareOpenDataClient>().GetPageAsync("item", cancellationToken: host.Caller),
        ["Coverages"] = host => host.Client<HonuaOgcCoveragesClient>().GetLandingPageAsync(cancellationToken: host.Caller),
        ["Edr"] = host => host.Client<HonuaEdrClient>().GetLandingPageAsync(cancellationToken: host.Caller),
        ["FormPackage"] = host => new FormPackageClient(host.HttpClient).DownloadPublishedAsync("inspections", host.Caller),
        ["Maps"] = host => host.Client<HonuaOgcMapsClient>().GetLandingPageAsync(cancellationToken: host.Caller),
        ["Mcp"] = host => host.Client<HonuaMcpClient>().ListToolsAsync(cancellationToken: host.Caller),
        ["OData"] = host => host.Client<HonuaODataClient>().GetServiceDocumentAsync(cancellationToken: host.Caller),
        ["OgcFeatures"] = host => host.Client<HonuaOgcFeaturesClient>().GetLandingPageAsync(cancellationToken: host.Caller),
        ["Processes"] = host => host.Client<HonuaProcessesClient>().ListProcessesAsync(cancellationToken: host.Caller),
        ["Records"] = host => host.Client<HonuaOgcRecordsClient>().GetLandingPageAsync(cancellationToken: host.Caller),
        ["Scenes"] = host => host.Client<HonuaSceneClient>().ListSceneCatalogAsync(cancellationToken: host.Caller),
        ["SensorThings"] = host => host.Client<HonuaSensorThingsClient>().GetServiceDocumentAsync(cancellationToken: host.Caller),
        ["Spec"] = host => host.Client<HonuaSpecClient>().PlanAsync(Spec, cancellationToken: host.Caller),
        ["Stac"] = host => host.Client<HonuaStacClient>().GetLandingPageAsync(cancellationToken: host.Caller),
        ["Styles"] = host => host.Client<HonuaOgcStylesClient>().ListStylesAsync(cancellationToken: host.Caller),
        ["Temporal"] = host => host.Client<HonuaTemporalClient>().GetCapabilitiesAsync("parcels", 0, cancellationToken: host.Caller),
        ["Terrain"] = host => host.Client<HonuaTerrainClient>().GetTerrainRgbMetadataAsync("dem", cancellationToken: host.Caller),
        ["Tiles"] = host => host.Client<HonuaOgcTilesClient>().ListCollectionTilesetsAsync("parcels", cancellationToken: host.Caller),
        ["WorkTask"] = host => host.Client<WorkTaskClient>().GetActorSessionAsync(cancellationToken: host.Caller),
        ["Zarr"] = host => host.Client<HonuaZarrClient>().GetMetadataAsync(host.AddressOf("store"), cancellationToken: host.Caller),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> GeoServices = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["FeatureServer"] = host => host.Client<HonuaFeatureServerClient>().GetLayerInfoAsync("parcels", 0, cancellationToken: host.Caller),
        ["FeatureServerQuery"] = host => host.Client<HonuaFeatureServerClient>().QueryAsync("parcels", 0, new FeatureServerQueryParams { Where = "1=1" }, cancellationToken: host.Caller),
        ["Geocoding"] = host => host.Client<HonuaGeocodingClient>().ForwardGeocodeAsync("1 Main Street", cancellationToken: host.Caller),
        ["GeometryServer"] = host => host.Client<HonuaGeometryServerClient>().LengthsAsync(
            new LengthsRequest { Polylines = [JsonSerializer.SerializeToElement(new { paths = Array.Empty<int>() })], SpatialReference = 4326 }, cancellationToken: host.Caller),
        ["ImageServer"] = host => host.Client<HonuaImageServerClient>().GetServiceMetadataAsync("imagery", cancellationToken: host.Caller),
        ["MapServer"] = host => host.Client<HonuaMapServerClient>().GetServiceInfoAsync("basemap", cancellationToken: host.Caller),
        ["Portal"] = host => host.Client<HonuaPortalClient>().GetInfoAsync(cancellationToken: host.Caller),
        ["Printing"] = host => host.Client<HonuaPrintingClient>().GetServiceInfoAsync(cancellationToken: host.Caller),
        ["RasterData"] = host => host.Client<HonuaImageServerRasterDataClient>().GetRasterMetadataAsync(
            new RasterMetadataRequest { Source = new SpatialDataSource { ServiceId = "imagery" } }, host.Caller),
        ["ReplicaSync"] = host => host.Client<ReplicaSyncClient>().CreateReplicaAsync("parcels", "field", cancellationToken: host.Caller),
        ["Routing"] = host => host.Client<HonuaRoutingClient>().GetServiceAreaAsync(
            new RoutingLocation { Coordinate = new RoutingCoordinate(-157.8, 21.3) }, TimeSpan.FromMinutes(5), cancellationToken: host.Caller),
        ["VectorTileServer"] = host => host.Client<HonuaVectorTileServerClient>().GetServiceMetadataAsync("basemap", cancellationToken: host.Caller),
        ["VersionManagement"] = host => host.Client<HonuaVersionManagementClient>().GetServiceInfoAsync("parcels", cancellationToken: host.Caller),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Ows = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["Wcs"] = host => host.Client<HonuaWcsClient>().GetCapabilitiesAsync("dem", cancellationToken: host.Caller),
        ["Wfs"] = host => host.Client<HonuaWfsClient>().GetCapabilitiesAsync(cancellationToken: host.Caller),
        ["WfsCount"] = host => host.Client<HonuaWfsClient>().GetFeatureCountAsync("parcels", cancellationToken: host.Caller),
        ["Wms"] = host => host.Client<HonuaWmsClient>().GetCapabilitiesAsync("basemap", cancellationToken: host.Caller),
        ["Wmts"] = host => host.Client<HonuaWmtsClient>().GetCapabilitiesAsync("basemap", cancellationToken: host.Caller),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Binary = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["CogTile"] = host => host.Client<HonuaCogClient>().GetTileAsync(1, new CogTileRequest { Z = 0, X = 0, Y = 0 }, cancellationToken: host.Caller),
        ["PmTiles"] = host => host.Client<HonuaPmTilesClient>().GetHeaderAsync(host.AddressOf("tiles.pmtiles"), cancellationToken: host.Caller),
        ["StaticMap"] = host => host.Client<HonuaStaticMapClient>().GetMapAsync(new StaticMapRequest { ServiceId = "basemap", Center = new StaticMapCenter(0, 0, 1) }, cancellationToken: host.Caller),
        ["TerrainTile"] = host => host.Client<HonuaTerrainClient>().GetTerrainRgbTileAsync("dem", new TerrainTileRequest(0, 0, 0), cancellationToken: host.Caller),
        ["VectorTile"] = host => host.Client<HonuaOgcTilesClient>().GetTileAsync("parcels", "WebMercatorQuad", 0, 0, 0, cancellationToken: host.Caller),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Writes = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["Admin"] = host => host.Client<HonuaAdminClient>().CreateRoleAsync(new CreateRoleRequest { Name = "editor" }, cancellationToken: host.Caller),
        ["ConsoleShare"] = host => host.Client<HonuaConsoleShareClient>().CreatePublicLinkAsync("share", new HonuaPublicLinkRequest(), cancellationToken: host.Caller),
        ["FeatureServer"] = host => host.Client<HonuaFeatureServerClient>().ApplyEditsAsync("parcels", 0, new FeatureServerEditRequest { Deletes = [1] }, cancellationToken: host.Caller),
        ["OData"] = host => host.Client<HonuaODataClient>().CreateEntityAsync("Features", new ODataEntityWriteRequest { Payload = JsonElement.Parse("{}") }, host.Caller),
        ["OgcFeatures"] = host => host.Client<HonuaOgcFeaturesClient>().CreateItemAsync("parcels", new OgcFeature(), cancellationToken: host.Caller),
        ["PublishedForm"] = host => host.Client<PublishedFormSubmissionClient>().SubmitAsync(
            new PublishedFormSubmission { FormId = "bridge", RequestJson = """{"formVersion":3,"operation":"create","idempotencyKey":"record-7","values":{}}""" }, host.Caller),
        ["ReplicaSync"] = host => host.Client<ReplicaSyncClient>().CreateReplicaAsync("parcels", "field", cancellationToken: host.Caller),
        ["Spec"] = host => host.Client<HonuaSpecClient>().CancelAsync("token", cancellationToken: host.Caller),
        ["VersionManagement"] = host => host.Client<HonuaVersionManagementClient>().DeleteVersionAsync("parcels", "7b0c1b52-6f0e-4d6b-8c35-3b5d5a0c8f11", host.Caller),
        ["Wfs"] = host => host.Client<HonuaWfsClient>().SendRawTransactionAsync("<Transaction/>", cancellationToken: host.Caller),
    };

    /// <summary>Calls that send a POST and change no data.</summary>
    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> PostReads = new Dictionary<string, Func<RestClientHost, Task>>
    {
        ["AlertRuleTest"] = host => host.Client<HonuaAdminClient>().TestAlertRuleAsync(
            new AlertRuleTestRequest { Rule = new AlertRuleRequest { ServiceId = "fleet", RuleName = "north", TriggerType = "enter" } }, host.Caller),
        ["BatchGeocode"] = host => host.Client<HonuaGeocodingClient>().BatchGeocodeAsync(["1 Main Street"], cancellationToken: host.Caller),
        ["DeployPlan"] = host => host.Client<HonuaAdminClient>().CreateDeployPlanAsync(
            new CreateDeployPlanRequest { TargetId = "production", DesiredRevision = "2" }, host.Caller),
        ["DraftConnectionTest"] = host => host.Client<HonuaAdminClient>().TestDraftConnectionAsync(
            new CreateSecureConnectionRequest { Name = "gis", Host = "db", DatabaseName = "gis", Username = "reader" }, host.Caller),
        ["EncryptionValidation"] = host => host.Client<HonuaAdminClient>().ValidateEncryptionAsync(host.Caller),
        ["ImageExport"] = host => host.Client<HonuaImageServerClient>().ExportImageAsync(
            new ExportImageRequest { ServiceId = "imagery", BoundingBox = new ImageServerExtent(), Width = 1, Height = 1 }, host.Caller),
        ["MapExport"] = host => host.Client<HonuaPrintingClient>().ExportMapAsync(
            new PrintMapRequest { RawMapJson = "{}" }, host.Caller),
        ["MigrationScan"] = host => host.Client<HonuaAdminClient>().ScanMigrationSourceAsync(new MigrationInventoryScanRequest { SourceKind = "geoservices", SourceUrl = "https://source.example.test" }, cancellationToken: host.Caller),
        ["MigrationScanSet"] = host => host.Client<HonuaAdminClient>().ScanMigrationSourceAsync(new MigrationInventoryScanRequest { SourceKind = "geoservices", SourceUrl = "https://source.example.test" }, "all", cancellationToken: host.Caller),
        ["OidcProviderTest"] = host => host.Client<HonuaAdminClient>().TestOidcProviderAsync(Guid.Empty, host.Caller),
        ["RollbackPlan"] = host => host.Client<HonuaTemporalClient>().PlanRollbackAsync(
            "parcels", 0, new TemporalRollbackPlanRequest { Checkpoint = TemporalCheckpoint.ForGeneration(1) }, host.Caller),
        ["ServiceDiscovery"] = host => host.Client<HonuaAdminClient>().DiscoverGeoservicesServiceAsync(
            new GeoservicesDiscoverRequest { ServiceUrl = "https://gis.example.test/rest" }, host.Caller),
    };

    public static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task>> Reads =
        Json.Concat(GeoServices).Concat(Ows).Concat(Binary).ToDictionary();
}
