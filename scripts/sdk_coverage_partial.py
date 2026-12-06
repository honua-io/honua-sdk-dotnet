"""Partial SDK capability entries."""

from __future__ import annotations

from typing import Any

PARTIAL_ENTRIES: list[dict[str, Any]] = [
    {
        "key": 'format.geoparquet',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.OgcFeatures.IHonuaOgcFeaturesClient.GetItemsStreamAsync'],
        "note": 'Stream-only raw GeoParquet download via OGC API Features (OgcFeaturesFormat.Parquet); this SDK does not include a GeoParquet decoder or write/import client.',
    },
    {
        "key": 'serve.ogc-api-tiles',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Tiles.IHonuaOgcTilesClient'],
        "note": 'IHonuaOgcTilesClient ships in source under Honua.Sdk.OgcFeatures, but OGC API Tiles is not supported or certified in the .NET SDK for the 2026.1 release line (see README.md and docs/compatibility.md).',
    },
    {
        "key": 'alerts.threshold',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminAlertsClient'],
        "note": 'Generic alert-rule CRUD (CreateAlertRuleAsync/UpdateAlertRuleAsync) passes AlertRuleRequest.TriggerType and Channels through as opaque strings. The SDK ships no typed threshold-specific request/response shape and does not validate threshold semantics client-side.',
    },
    {
        "key": 'alerts.dwell',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminAlertsClient'],
        "note": 'Same generic AlertRuleRequest.TriggerType/Channels passthrough as alerts.threshold; no dwell-duration-specific typed fields or client-side dwell evaluation ships in this SDK.',
    },
    {
        "key": 'alerts.enter-exit',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Admin.IHonuaAdminAlertsClient'],
        "note": 'Alert-zone CRUD (ListAlertZonesAsync/CreateAlertZoneAsync/etc.) plus generic rule CRUD supports configuring enter/exit zones, but TriggerType remains an opaque string -- the SDK has no typed enter-exit request shape or client-side geofence evaluation for alerting.',
    },
    {
        "key": 'analytics.reporting',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Studio.IHonuaStudioReportsClient.GetReportAsync', 'Honua.Sdk.Studio.IHonuaStudioReportsClient.RenderReportAsync'],
        "note": 'Read/render only: retrieves and renders (Markdown/HTML) a structured analysis report for an already-completed job. The SDK does not submit or configure the analytics/report-generating job itself -- that goes through the generic IHonuaProcessesClient/IHonuaProcessGrpcClient job submission, not a typed analytics wrapper.',
    },
    {
        "key": 'enrichment.datasets',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Abstractions.Data.IHonuaEnrichmentDataClient'],
        "note": 'Honua.Sdk.Abstractions ships IHonuaEnrichmentDataClient as a provider-neutral contract (GetEnrichmentMetadataAsync/EnrichAsync), but this SDK contains no concrete HTTP-backed implementation of it -- no HonuaEnrichmentDataClient class exists in src/ yet.',
    },
    {
        "key": 'serve.elevation',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Abstractions.Data.IHonuaElevationDataClient'],
        "note": 'Same contract-only situation as enrichment.datasets: IHonuaElevationDataClient (SampleElevationAsync) is a shipped abstraction with no concrete implementing class in this SDK yet.',
    },
    {
        "key": 'serve.wfs',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Wfs.IHonuaWfsClient'],
        "note": 'WFS 2.0 read/query only (GetCapabilitiesAsync, DescribeFeatureTypeAsync, GetFeaturesAsync, hits-only count, auto-paging). No WFS-T Transaction (insert/update/delete) support ships in this SDK.',
    },
    {
        "key": 'serve.3d-tiles-scene',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Scenes.HonuaSceneClient', 'Honua.Sdk.Grpc.IHonuaSceneGrpcClient', 'Honua.Sdk.Grpc.IHonuaSceneTileGrpcClient'],
        "note": "The REST and gRPC scene clients discover and resolve 3D Tiles endpoints, acquire protected HTTP asset sessions, and fetch/stream tile payloads via gRPC TileService; renderer/display code is explicitly out of scope for this SDK (see AGENTS.md 'Does Not Belong Here').",
    },
    {
        "key": 'serve.i3s-scene',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Scenes.HonuaSceneClient'],
        "note": 'Same as serve.3d-tiles-scene: the scene client resolves the I3S endpoint URL and capability tag (HonuaSceneCapabilities.I3s) only; it does not parse or serve the I3S scene-layer protocol itself.',
    },
    {
        "key": 'styling.defaults',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.OgcFeatures.Styles.IHonuaOgcStylesClient.ListStylesAsync'],
        "note": 'Read-only: the OgcStylesList.Default field surfaces which style is the server-declared default. The SDK has no call to designate or change the default style.',
    },
    {
        "key": 'import.geoserver',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Admin.HonuaAdminMigrationClientExtensions.ScanMigrationSourceAsync'],
        "note": 'Covers migration-source scanning and inventory/manifest/parity-evidence/readiness-attestation generation only (sourceKind: "geoserver"), producing MigrationSourceInventoryArtifact / MigrationManifestArtifact / MigrationParityEvidenceArtifact / MigrationReadinessAttestation. The SDK has no apply/cutover call that loads a scanned GeoServer source\'s data or config into Honua.',
    },
    {
        "key": 'import.geoservices',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Admin.HonuaAdminMigrationClientExtensions.ScanMigrationSourceAsync'],
        "note": 'Same as import.geoserver: scan/manifest/parity-evidence/readiness-attestation generation only (sourceKind: "geoservices"), no apply/execute call.',
    },
    {
        "key": 'process.geoprocessing',
        "status": 'partial',
        "entrypoints": ['Honua.Sdk.Processes.IHonuaProcessesClient.SubmitJobAsync', 'Honua.Sdk.Processes.HonuaGeoprocessingFluentExtensions', 'Honua.Sdk.Grpc.IHonuaProcessGrpcClient.SubmitJobAsync'],
        "note": "Generic job submission/poll/cancel by processId works against any registered geoprocessing tool, and HonuaGeoprocessingFluentExtensions adds typed fluent helpers for buffer, dissolve, and overlay transforms; other GP-backed analytics.* operations remain generic job submission. IHonuaProcessGrpcClient's own doc comments flag that its synchronous ExecutePlanAsync/ExecutePlanStreamAsync methods may return Unimplemented on current Honua Server deployments -- the reliable path is async submit-then-poll.",
    },
]
