---
type: index
title: "Honua .NET SDK documentation"
description: "What this docs directory holds and in what order to read it, from the quickstart through the per-surface guides to the hosted API reference."
resource: "https://github.com/orgs/honua-io/packages?repo_name=honua-sdk-dotnet"
tags: [sdk, dotnet, navigation]
---
# Honua .NET SDK documentation

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

> Hosted API reference: <https://honua-io.github.io/honua-sdk-dotnet/> (deployed from `trunk` via `.github/workflows/docs.yml`).

An index of the public documentation that ships alongside the
[Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md). Pick the doc that matches your task.

## Get started

- [Architecture overview](architecture.md) — a one-page map of the 18 packages (meta plus 17 sub-packages) and the separate CLI tool, how they compose, and which one to depend on.
- [Quickstart](quickstart.md) — build a console app that talks gRPC + REST in 5 minutes.
- [API reference](api-reference.md) — how to browse the full XML-doc API surface (IDE hover, local DocFX site, or GitHub source).
- [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md) — NuGet, GitHub Packages, version policy, server compatibility baseline.
- [Authentication](authentication.md) — credential providers, refresh, HTTPS-only transport, diagnostics.
- [Console client contracts](console-client-contracts.md) — Blazor Web and MAUI host contract map, route guards, environment profiles, native mTLS state, and fixtures.
- [Browser / WASM support](browser-wasm-support.md) — supported surface, gRPC-Web, host-side constraints.
- [Troubleshooting](troubleshooting.md) — concrete failure modes and fixes for configuration, auth, retry, CORS, compatibility, Catalog/Records/STAC/Scenes, and offline sync.
- [Sanitized diagnostic bundles](diagnostic-bundles.md) — `honua doctor` capture, consent, schema provenance, privacy boundary, and read-only replay.
- [XLSForm import and export](xlsform-cli.md) — `honua forms import|export` against a server, and `--local` conversion without one.

## Capability guides

- [Client behavior](client-behavior.md) — timeout, retry, error, pagination, and typed endpoint coverage behavior.
- [Feature edits](feature-edits.md) — shared edit abstraction, gRPC support, provider-specific write surface.
- [Branch versioning](branch-versioning.md) — version lifecycle, `IAsyncDisposable` read/edit sessions, conflict inspection/resolution, reconcile, and post.
- [Cloud-native formats](cloud-native-formats.md) — PMTiles v3 archives, Zarr v2/v3 arrays, FlatGeobuf, and GeoParquet readers.
- [Terrain and VectorTileServer](terrain-and-vector-tiles.md) — Terrain-RGB and Quantized-Mesh elevation clients, `TerrainElevationDecoder`, and VectorTileServer styles/tiles.
- [MapServer, WMS, and WMTS](map-wms-wmts.md) — GeoServices MapServer plus OGC WMS 1.3.0/1.1.1 and WMTS 1.0.0 compatibility clients.
- [Printing, StaticMap, temporal history, H3, and WebSocket streams](printing-static-temporal-h3-streaming.md) — layout exports, static map rendering, temporal as-of/diff/timeline/rollback, H3 aggregation, and live feature streams.
- [MCP client and Microsoft.Extensions.AI tools](mcp-and-ai-tools.md) — Streamable-HTTP MCP client, `AsAIFunctionsAsync` bridge, and local agent safety guardrails.
- [Admin alerts, webhook channels, schedules, and import/export](admin-ops-automation.md) — alert rules and incidents, channel pause/resume and redrive, cron schedules, and dataset import/export.
- [Geometry analysis](geometry-analysis.md) — NetTopologySuite + ProjNet geometry, CRS transforms, planar predicates.
- [Geofencing](geofencing.md) — evaluation contracts, dwell logic, geofence sources.
- [Scenes](scenes.md) — scene discovery, render endpoint resolution, offline scene packages.
- [Offline sync core](offline-sync-core.md) — planner, checkpoints, conflicts, change journals, storage.
- [Spec workspace contracts](spec-workspace-contracts.md) — package ownership and fixtures for spec validate/plan/apply and cached artifact retrieval.
- [Source facade](source-facade.md) — source descriptors, protocol aliases, capabilities, native escape hatches.
- [Plugin contracts](plugin-contracts.md) — host-neutral plugin manifests, permissions, compatibility.
- [Metadata catalog parity](metadata-catalog-parity.md) — Catalog vs OGC API Records vs STAC surface comparison.
- [Capability feature map](features/README.md) — current capability snapshot per protocol.
- [Capability coverage snapshot](capability-coverage.md) — `sdk-coverage.v1.json` schema, generation, and CI drift gate for the cross-repo capability matrix.

## Operations

- [Release and NuGet publishing](release.md) — versioning, release tags, dry runs, nuget.org, and GitHub Packages.
- [Upgrading to 7.0.0](migration-7.0.md) — breaking changes in `7.0.0` and exact code updates when upgrading from `6.x`.
- [Upgrading to 6.0.0](migration-6.0.md) — breaking changes in `6.0.0` and exact code updates when upgrading from `5.x`.
- [Compatibility and upgrade policy](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/COMPATIBILITY.md) — lockstep SemVer, 2-minor `[Obsolete]` deprecation window, additive-facet interface rules, and CI guardrails.
- [Compatibility](compatibility.md) — server matrix and CI API compatibility gate before publish.
- [Staging integration](staging-integration.md) — staging environment inputs, CI evidence, follow-on tickets.
- [Protocol integration tests](protocol-integration-tests.md) — Testcontainers-backed coverage and fixture contract.
- [Demo suite](demo-suite.md) — deterministic end-to-end demo workflows used in CI.

## Contributor / internal

[`docs/internal/`](internal/README.md) holds contributor-facing material:
backlog cadence, capability backlog, repo-boundary and contract-harmonization
notes, and server transport ownership. These are not part of the consumer
documentation surface.
