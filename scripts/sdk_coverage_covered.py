"""Covered SDK capability entries."""

from __future__ import annotations

from typing import Any

COVERED_ENTRIES: list[dict[str, Any]] = [
    {
        "key": 'admin.control-plane',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminConnectionsClient', 'Honua.Sdk.Admin.IHonuaAdminServicesClient', 'Honua.Sdk.Admin.IHonuaAdminUsersClient', 'Honua.Sdk.Admin.IHonuaAdminRolesClient', 'Honua.Sdk.Admin.IHonuaAdminConfigClient'],
    },
    {
        "key": 'ai.mcp-discovery',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.AI.HonuaAgentToolkit', 'Honua.Sdk.AI.Tools.HonuaAgentToolRegistry', 'Honua.Sdk.AI.Mcp.IHonuaMcpClient'],
    },
    {
        "key": 'ai.spec-apply',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Spec.IHonuaSpecClient.ApplyAsync', 'Honua.Sdk.Spec.IHonuaSpecClient.CancelAsync'],
    },
    {
        "key": 'ai.spec-artifacts',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Spec.IHonuaSpecClient.GetArtifactAsync'],
    },
    {
        "key": 'analytics.buffer-aggregate',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Processes.HonuaGeoprocessingFluentExtensions.BufferAsync'],
    },
    {
        "key": 'editing.branch-versioning',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.VersionManagement.IHonuaVersionManagementClient', 'Honua.Sdk.GeoServices.VersionManagement.HonuaVersionManagementClient'],
    },
    {
        "key": 'editing.featureserver-edits',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.FeatureServer.IHonuaFeatureServerEditClient.ApplyEditsAsync'],
    },
    {
        "key": 'fieldops.forms',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Field.Forms.FormValidator', 'Honua.Sdk.Field.Forms.FieldFormSchemaMapper', 'Honua.Sdk.Field.Forms.CalculatedFieldEvaluator', 'Honua.Sdk.Field.Records.RecordWorkflow', 'Honua.Sdk.Field.Records.DuplicateDetector'],
    },
    {
        "key": 'fieldops.offline-sync',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Offline.OfflineSyncEngine', 'Honua.Sdk.Offline.OfflineDownloadPlanner', 'Honua.Sdk.Offline.ReplicaSyncClient'],
    },
    {
        "key": 'format.geoarrow',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Arrow.HonuaArrowStreamReader', 'Honua.Sdk.Arrow.FeatureServerArrowExtensions', 'Honua.Sdk.Arrow.OgcFeaturesArrowExtensions'],
    },
    {
        "key": 'geocoding.batch',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.Geocoding.IHonuaGeocodingClient.BatchGeocodeAsync', 'Honua.Sdk.Admin.Geocoding.IHonuaBatchGeocodingClient.BatchGeocodeDetailedAsync'],
    },
    {
        "key": 'geocoding.forward',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.Geocoding.IHonuaGeocodingClient.ForwardGeocodeAsync'],
    },
    {
        "key": 'geocoding.reverse',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.Geocoding.IHonuaGeocodingClient.ReverseGeocodeAsync'],
    },
    {
        "key": 'identity.oidc',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminIdentityClient.CreateOidcProviderAsync', 'Honua.Sdk.Admin.IHonuaAdminIdentityClient.TestOidcProviderAsync'],
    },
    {
        "key": 'identity.oidc-multi-provider',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminIdentityClient.ListOidcProvidersAsync', 'Honua.Sdk.Admin.IHonuaAdminIdentityClient.GetIdentityProvidersAsync'],
    },
    {
        "key": 'identity.portal-sharing',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.ConsoleShare.IHonuaConsoleShareClient.UpdateAccessAsync', 'Honua.Sdk.ConsoleShare.IHonuaConsoleShareClient.CreatePublicLinkAsync'],
    },
    {
        "key": 'identity.portal-token',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.ConsoleShare.IHonuaConsoleShareClient.CreateEmbedTokenAsync', 'Honua.Sdk.GeoServices.Portal.IHonuaPortalClient.GenerateTokenAsync'],
    },
    {
        "key": 'operations.proposals',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminOpsClient.ListProposalsAsync', 'Honua.Sdk.Admin.IHonuaAdminOpsClient.GetProposalAsync', 'Honua.Sdk.Admin.IHonuaAdminOpsClient.ApproveProposalAsync', 'Honua.Sdk.Admin.IHonuaAdminOpsClient.RejectProposalAsync'],
    },
    {
        "key": 'ops.observability',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminObservabilityClient'],
    },
    {
        "key": 'plugin.sdk',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Abstractions.Plugins.HonuaPluginManifest'],
    },
    {
        "key": 'printing.layout-templates',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.Printing.IHonuaPrintingClient', 'Honua.Sdk.GeoServices.Printing.PrintLayoutTemplates'],
    },
    {
        "key": 'printing.pdf-output',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.Printing.IHonuaPrintingClient', 'Honua.Sdk.GeoServices.Printing.PrintOutputFormat'],
    },
    {
        "key": 'process.ogc-api-processes',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Processes.IHonuaProcessesClient'],
    },
    {
        "key": 'raster.cloud-cog-serving',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Cog.IHonuaCogClient', 'Honua.Sdk.Cog.HonuaCogClient', 'Honua.Sdk.Cog.HonuaCogSession'],
    },
    {
        "key": 'raster.multidim-coverage',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Cog.Zarr.IHonuaZarrClient', 'Honua.Sdk.Cog.Zarr.HonuaZarrClient'],
    },
    {
        "key": 'raster.terrain-rgb',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Coverages.Terrain.IHonuaTerrainClient.GetTerrainRgbMetadataAsync', 'Honua.Sdk.Coverages.Terrain.IHonuaTerrainClient.GetTerrainRgbTileAsync', 'Honua.Sdk.Coverages.Terrain.HonuaTerrainClient'],
    },
    {
        "key": 'routing.solve',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.Routing.HonuaRoutingClient'],
    },
    {
        "key": 'scene.catalog',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Scenes.HonuaSceneClient.ListScenesAsync', 'Honua.Sdk.Scenes.HonuaSceneClient.ListSceneCatalogAsync', 'Honua.Sdk.Scenes.HonuaSceneClient.ResolveSceneCatalogAsync', 'Honua.Sdk.Grpc.IHonuaSceneGrpcClient'],
    },
    {
        "key": 'serve.elevation',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Abstractions.Data.IHonuaElevationDataClient', 'Honua.Sdk.Coverages.Elevation.IHonuaElevationClient', 'Honua.Sdk.Coverages.Elevation.HonuaElevationClient'],
    },
    {
        "key": 'serve.geoservices-featureserver',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.FeatureServer.HonuaFeatureServerClient'],
    },
    {
        "key": 'serve.geoservices-geocodeserver',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Admin.Geocoding.IHonuaGeocodingClient'],
    },
    {
        "key": 'serve.geoservices-geometry-service',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.GeometryServer.HonuaGeometryServerClient'],
    },
    {
        "key": 'serve.geoservices-imageserver',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.ImageServer.HonuaImageServerClient', 'Honua.Sdk.GeoServices.ImageServer.HonuaImageServerRasterDataClient'],
    },
    {
        "key": 'serve.geoservices-mapserver',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.MapServer.IHonuaMapServerClient', 'Honua.Sdk.GeoServices.MapServer.HonuaMapServerClient'],
    },
    {
        "key": 'serve.geoservices-vectortileserver',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.VectorTileServer.IHonuaVectorTileServerClient', 'Honua.Sdk.GeoServices.VectorTileServer.HonuaVectorTileServerClient'],
    },
    {
        "key": 'serve.grpc',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Grpc.IHonuaGrpcClient', 'Honua.Sdk.Grpc.IHonuaGrpcFeatureClient', 'Honua.Sdk.Grpc.IFeatureReplicaPageClient', 'Honua.Sdk.Grpc.IHonuaProcessGrpcClient', 'Honua.Sdk.Grpc.IHonuaSceneGrpcClient', 'Honua.Sdk.Grpc.IHonuaSceneTileGrpcClient'],
    },
    {
        "key": 'serve.ogc-api-coverages',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Coverages.IHonuaOgcCoveragesClient', 'Honua.Sdk.Coverages.HonuaOgcCoveragesClient'],
    },
    {
        "key": 'serve.ogc-api-features',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.OgcFeatures.HonuaOgcFeaturesClient', 'Honua.Sdk.OgcFeatures.IHonuaOgcFeaturesEditClient', 'Honua.Sdk.OgcFeatures.IHonuaOgcFeaturesPatchClient'],
    },
    {
        "key": 'serve.ogc-api-records',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Catalogs.Records.HonuaOgcRecordsClient'],
    },
    {
        "key": 'serve.stac',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Catalogs.Stac.HonuaStacClient'],
    },
    {
        "key": 'serve.terrain-quantized-mesh',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Coverages.Terrain.IHonuaTerrainClient', 'Honua.Sdk.Coverages.Terrain.HonuaTerrainClient'],
    },
    {
        "key": 'serve.vector-tiles',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.VectorTileServer.IHonuaVectorTileServerClient', 'Honua.Sdk.Cog.PmTiles.IHonuaPmTilesClient'],
    },
    {
        "key": 'serve.wcs',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Coverages.Wcs.IHonuaWcsClient', 'Honua.Sdk.Coverages.Wcs.HonuaWcsClient'],
    },
    {
        "key": 'serve.wfs',
        "status": 'covered',
        "entrypoints": [
            'Honua.Sdk.OgcFeatures.Wfs.IHonuaWfsClient.GetFeaturesAsync',
            'Honua.Sdk.OgcFeatures.Wfs.IHonuaWfsTransactionClient.TransactionAsync',
            'Honua.Sdk.OgcFeatures.Wfs.IHonuaWfsTransactionClient.SendRawTransactionAsync',
        ],
    },
    {
        "key": 'serve.wms',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Wms.IHonuaWmsClient', 'Honua.Sdk.OgcFeatures.Wms.HonuaWmsClient'],
    },
    {
        "key": 'serve.wmts',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Wmts.IHonuaWmtsClient', 'Honua.Sdk.OgcFeatures.Wmts.HonuaWmtsClient'],
    },
    {
        "key": 'staticmap.high-dpi',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.StaticMap.IHonuaStaticMapClient', 'Honua.Sdk.GeoServices.StaticMap.StaticMapRequest'],
    },
    {
        "key": 'staticmap.large-dimensions',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.StaticMap.IHonuaStaticMapClient', 'Honua.Sdk.GeoServices.StaticMap.StaticMapRequest'],
    },
    {
        "key": 'staticmap.rich-overlays',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.GeoServices.StaticMap.IHonuaStaticMapClient', 'Honua.Sdk.GeoServices.StaticMap.StaticMapPath'],
    },
    {
        "key": 'streaming.feature-subscriptions',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.Abstractions.Features.IHonuaFeatureStreamClient', 'Honua.Sdk.OgcFeatures.Streaming.HonuaFeatureStreamClient'],
    },
    {
        "key": 'styling.ogc-api-styles',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Styles.IHonuaOgcStylesClient'],
    },
    {
        "key": 'temporal.filtering',
        "status": 'covered',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Temporal.IHonuaTemporalClient', 'Honua.Sdk.OgcFeatures.Temporal.HonuaTemporalClient'],
    },
]
