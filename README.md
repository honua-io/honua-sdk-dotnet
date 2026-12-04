# Honua .NET SDK

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](docs/native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

[![.NET SDK CI](https://github.com/honua-io/honua-sdk-dotnet/actions/workflows/ci.yml/badge.svg?branch=trunk)](https://github.com/honua-io/honua-sdk-dotnet/actions/workflows/ci.yml)
[![Docs](https://github.com/honua-io/honua-sdk-dotnet/actions/workflows/docs.yml/badge.svg?branch=trunk)](https://github.com/honua-io/honua-sdk-dotnet/actions/workflows/docs.yml)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/honua-io/honua-sdk-dotnet/badge)](https://scorecard.dev/viewer/?uri=github.com/honua-io/honua-sdk-dotnet)
[![License](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

Official .NET client libraries for [Honua](https://github.com/honua-io/honua-server),
a cloud-native geospatial server that exposes one shared capability set through
many protocol adapters. The SDK gives .NET applications typed, DI-friendly
clients for that surface: feature query/edit/streaming over gRPC, OGC API
Features, OGC WFS 2.0, GeoServices FeatureServer, OGC API Processes jobs, OGC
API Records + STAC catalogs, scene metadata, geocoding and routing, the Admin
REST API, NTS/ProjNet-backed geometry, and provider-neutral offline sync — all
sharing one options/auth/resilience pattern.

> **New here? Pick your path:**
> - Just want to call the server in 5 minutes → [docs/quickstart.md](docs/quickstart.md)
> - Want a map of the 19 packages and the separate CLI tool before you choose → [docs/architecture.md](docs/architecture.md)
> - Want to browse the public docs → [docs/README.md](docs/README.md)
> - Want to install public stable packages or configure the prerelease feed → [INSTALL.md](INSTALL.md)
> - Hit a problem → [docs/troubleshooting.md](docs/troubleshooting.md)

## Status

| | |
|---|---|
| Current version | 6.4.0 (single version across all packages, managed by Release Please; see [CHANGELOG.md](CHANGELOG.md)) | <!-- x-release-please-version -->
| Target frameworks | `net11.0` across all packages — building this repository from source requires the pinned .NET 11 SDK (`global.json`) |
| Package feed | Stable packages are publicly available on [nuget.org](https://www.nuget.org/packages/Honua.Sdk/) and install anonymously. GitHub Packages is the authenticated stable mirror and the only prerelease feed; see [Install](#install). |
| API stability | SemVer with a formal [upgrade and breaking-change policy](COMPATIBILITY.md) and CI [public-API compatibility gate](docs/compatibility.md); breaking changes only in majors |
| License | [Apache 2.0](LICENSE) |

Current SDK capabilities are summarized in [docs/features/README.md](docs/features/README.md).
OGC API Tiles is supported via `HonuaOgcTilesClient` (`IHonuaOgcTilesClient` in `Honua.Sdk.OgcFeatures`,
registered with `AddHonuaOgcTiles` or `UseOgcTiles = true`); for the pinned 2026.1 (`1.12.0`) historical baseline, see
[2026.1 protocol support limits](docs/compatibility.md#20261-protocol-support-limits).

## Packages

| Package | Description |
|---------|-------------|
| **Honua.Sdk** | **Umbrella / meta package -- recommended starting point.** One install + one `AddHonua(o => o.BaseAddress = ...)` registers every enabled sub-package. Pick the narrower packages directly if you want fewer transitive dependencies. |
| **Honua.Sdk.Abstractions** | Shared feature query/edit/stream abstractions, source facades, Console shell/route/environment contracts, host-neutral plugin manifests, and browser-safe offline sync contracts (manifests, sync state, checkpoints, conflicts, storage) |
| **Honua.Sdk.Offline** | Provider-neutral offline push/pull planner and sync engine over the shared feature abstractions |
| **Honua.Sdk.Grpc** | gRPC client for `FeatureService` and native `ProcessService` jobs -- typed queries, feature streaming, edits, spatial filters, job lifecycle |
| **Honua.Sdk.Admin** | Admin REST client -- services, layers, connections, styles, metadata, RBAC/users, alerts, observability, feature-event replay, streaming operations |
| **Honua.Sdk.Processes** | Browser-safe OGC API Processes REST client -- process discovery, async jobs, polling, dismissal, results, shared job models |
| **Honua.Sdk.Spec** | Spec workspace REST/SSE client -- validate, plan, apply stream, cancel, cached artifact retrieval |
| **Honua.Sdk.Studio** | **Preview.** Console Studio analysis-report read client -- retrieve the structured report envelope and render Markdown/HTML for completed jobs. Studio is not a 2026.1 GA surface. |
| **Honua.Sdk.ConsoleShare** | Console Share clients -- read share detail, update access, validate dependency closure, manage public-link / embed-token lifecycle, drive scheduled exports and traffic, and publish open-data (DCAT / STAC) |
| **Honua.Sdk.Coverages** | OGC API Coverages and WCS 2.0.1 raster coverage clients -- landing page, conformance, collections, schema, streaming GeoTIFF/PNG coverage subsetting & scaling, WCS GetCapabilities/DescribeCoverage/GetCoverage, and `IHonuaRasterDataClient` |
| **Honua.Sdk.Arrow** | Opt-in Apache Arrow columnar streaming extensions over OGC API Features (`f=arrow`) and GeoServices FeatureServer (`f=arrow`) returning `IAsyncEnumerable<RecordBatch>` |
| **Honua.Sdk.Cog** | Cloud-Optimized GeoTIFF (COG) managed tile client (`IHonuaCogClient`), bounded HTTP Range session (`HonuaCogSession`), support-matrix evaluator, promotion/budget exceptions, and `IHonuaRasterDataClient` |
| **Honua.Sdk.AI** | Opt-in, NativeAOT-compatible `Microsoft.Extensions.AI` (`AIFunction`) and MCP tool adapters (`HonuaAgentToolkit`) with read-only-by-default `HonuaAgentSafetyPolicy` guardrails |
| **Honua.Sdk.Field** | Field form, validation, calculated field, duplicate detection, and record workflow contracts |
| **Honua.Sdk.Geometry** | NTS/ProjNet-backed geometry conversion, spatial references, projection, planar analysis, and geofence evaluation |
| **Honua.Sdk.GeoServices** | GeoServices FeatureServer read/query/edit client -- service/layer metadata, query, count, IDs, extent, statistics, apply-edits -- plus NAServer routing and the ImageServer raster client (`IHonuaRasterDataClient`: raster metadata, coverage statistics, windowed reads) |
| **Honua.Sdk.Scenes** | Scene metadata client -- list/detail/resolve scene endpoints plus offline scene package contracts |
| **Honua.Sdk.OgcFeatures** | OGC API Features, OGC API Tiles (`HonuaOgcTilesClient`), OGC API Styles, and WFS 2.0 client -- landing page, conformance, collections, queryables, items, vector/raster tiles, plus WFS GetCapabilities / GetFeature (GeoJSON) / DescribeFeatureType |
| **Honua.Sdk.Catalogs** | OGC API Records + STAC catalog client -- landing pages, conformance, collections, item / record pages, GET/POST search with paging, raw JSON |
| **Honua.Sdk.Cli** | `honua doctor` .NET tool -- schema-pinned sanitized diagnostic bundles, anonymous capability probe, and bounded read-only replay |
| *Geocoding* (in Admin) | Forward/reverse geocoding and autocomplete via `IHonuaGeocodingClient` |

Browser and WebAssembly consumers should start with
[docs/browser-wasm-support.md](docs/browser-wasm-support.md). The browser-safe
surface is contracts plus REST clients over browser `HttpClient` (validated by
a trim-safety CI workflow); native gRPC, local storage engines, background
schedulers, and display renderers stay out of SDK core.

## Install

Every `Honua.Sdk*` package is on
[nuget.org](https://www.nuget.org/packages/Honua.Sdk/) and installs anonymously:

```bash
# Easiest: the umbrella pulls in the core Honua.Sdk.* client packages.
dotnet add package Honua.Sdk
# Optional add-ons (install separately when needed):
# dotnet add package Honua.Sdk.Arrow
# dotnet add package Honua.Sdk.AI
```

<details>
<summary>Want narrower dependencies? Install per-package instead.</summary>

```bash
dotnet add package Honua.Sdk.Abstractions
dotnet add package Honua.Sdk.Offline
dotnet add package Honua.Sdk.Grpc
dotnet add package Honua.Sdk.Admin
dotnet add package Honua.Sdk.Processes
dotnet add package Honua.Sdk.Spec
dotnet add package Honua.Sdk.Studio
dotnet add package Honua.Sdk.ConsoleShare
dotnet add package Honua.Sdk.Coverages
dotnet add package Honua.Sdk.Arrow
dotnet add package Honua.Sdk.Cog
dotnet add package Honua.Sdk.AI
dotnet add package Honua.Sdk.Field
dotnet add package Honua.Sdk.Geometry
dotnet add package Honua.Sdk.GeoServices
dotnet add package Honua.Sdk.Scenes
dotnet add package Honua.Sdk.OgcFeatures
dotnet add package Honua.Sdk.Catalogs
```

</details>

Channel policy is explicit and fail-closed: a stable tag must publish the
complete package inventory to both nuget.org and GitHub Packages, or the release
fails. **Prereleases stay on the authenticated GitHub Packages feed only** - see
[INSTALL.md](INSTALL.md#prereleases-and-the-github-packages-mirror) if you need one.

Install the support-safe diagnostics tool separately:

```bash
dotnet tool install --global Honua.Sdk.Cli
honua doctor --help
```

See [Sanitized diagnostic bundles](docs/diagnostic-bundles.md) for capture,
consent, privacy, and replay guidance.

## Quick usage

A complete `Program.cs` for a `dotnet new console` project. Besides the
`Honua.Sdk` package from [Install](#install), it uses the .NET Generic Host:

```bash
dotnet add package Microsoft.Extensions.Hosting
```

It reads your server's addresses, an admin API key and a published layer from
environment variables. Set them first, replacing the `<...>` values (the
[quickstart](docs/quickstart.md#before-you-start-point-the-samples-at-your-server)
explains where each value comes from):

```bash
export HONUA_URL="http://localhost:8080"        # the server's HTTP address
export HONUA_GRPC_URL="http://localhost:8081"   # the server's gRPC (HTTP/2 cleartext) address
export HONUA_API_KEY="<your-api-key>"           # an admin API key
export HONUA_SERVICE_ID="<your-service-id>"     # the serviceName of a published layer
export HONUA_LAYER_ID="<your-layer-id>"         # that layer's layerId (a number)
```

<!-- doc-run: file=Program.cs -->
```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Honua.Sdk;
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);   // keep per-request logs out of the output

// One call registers every enabled Honua SDK client. Set GrpcBaseAddress when
// honua-server serves HTTP and gRPC (HTTP/2 cleartext) on separate ports.
// Flip the situational Use* flags to opt in to OgcTiles, Scenes, Spec, Studio,
// ConsoleShare, Stac, OgcRecords, GeoServices, Routing, or ImageServer (raster).
builder.Services.AddHonua(o =>
{
    o.BaseAddress = new Uri(Env("HONUA_URL"));
    o.GrpcBaseAddress = new Uri(Env("HONUA_GRPC_URL"));
    o.ApiKey = Env("HONUA_API_KEY");
    // or: o.BearerTokenProvider = ct => tokenCache.GetAccessTokenAsync(ct);
});

using var host = builder.Build();
var grpc = host.Services.GetRequiredService<IHonuaGrpcClient>();

var response = await grpc.QueryFeaturesAsync(new QueryFeaturesRequest
{
    ServiceId         = Env("HONUA_SERVICE_ID"),
    LayerId           = int.Parse(Env("HONUA_LAYER_ID")),
    Where             = "1=1",   // or a filter on your own fields, e.g. "status = 'open'"
    IncludeGeometry   = true,
    Limit             = 10,
});

foreach (var feature in response.Features)
{
    Console.WriteLine($"{feature.Id}: " +
        string.Join(", ", feature.Attributes.Select(a => $"{a.Key}={a.Value}")));
}

static string Env(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");
```

```bash
dotnet run
```

It prints one line per feature (at most 10): the feature id and its attributes.

<details>
<summary>Want to register individually instead of using the umbrella?</summary>

The per-package `AddHonua*` extensions remain available and unchanged for
callers who want explicit, narrow control. This `Program.cs` registers the
clients one by one and runs the Admin client's server compatibility check:

<!-- doc-run: file=Program.cs -->
```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Honua.Sdk.Admin;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.Processes.Extensions;
using Honua.Sdk.Studio.Extensions;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

var serverUri = new Uri(Env("HONUA_URL"));
var apiKey = Env("HONUA_API_KEY");

builder.Services.AddHonuaGrpc       (o => { o.BaseAddress = new Uri(Env("HONUA_GRPC_URL")); o.ApiKey = apiKey; });
builder.Services.AddHonuaAdmin      (o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; }); // + IHonuaCatalogClient
builder.Services.AddHonuaGeocoding  (o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
builder.Services.AddHonuaWfs        (o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
builder.Services.AddHonuaOgcFeatures(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
builder.Services.AddHonuaProcesses  (o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
builder.Services.AddHonuaStudio     (o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });

using var host = builder.Build();
var admin = host.Services.GetRequiredService<IHonuaAdminClient>();

var compatibility = await admin.CheckCompatibilityAsync();
Console.WriteLine($"Server supported by this SDK: {compatibility.IsSupported}");

static string Env(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");
```

```bash
dotnet run
```

</details>

## Beyond the quickstart

The deeper capabilities each have their own guide:

| Topic | Guide |
|---|---|
| Authentication, providers, token refresh, mTLS | [docs/authentication.md](docs/authentication.md) |
| Apply edits over gRPC / OGC / GeoServices | [docs/feature-edits.md](docs/feature-edits.md) |
| Streaming + paging via `IAsyncEnumerable<T>`, retry / timeout / resilience defaults | [docs/client-behavior.md](docs/client-behavior.md) |
| Shared `IHonuaFeatureQueryClient` abstraction | [docs/source-facade.md](docs/source-facade.md) |
| Catalog / OGC Records / STAC discovery | [docs/metadata-catalog-parity.md](docs/metadata-catalog-parity.md) |
| Plugin contracts (manifests, permissions) | [docs/plugin-contracts.md](docs/plugin-contracts.md) |
| Console shell / route guards / environment profiles / Studio reports | [docs/console-client-contracts.md](docs/console-client-contracts.md) |
| Offline sync (planner, conflicts, manifests) | [docs/offline-sync-core.md](docs/offline-sync-core.md) |
| Field form / validation / record workflow | [Honua.Sdk.Field README](src/Honua.Sdk.Field/README.md) |
| WFS 2.0 query surface | [Honua.Sdk.OgcFeatures README](src/Honua.Sdk.OgcFeatures/README.md) |
| Admin compatibility gate | [docs/compatibility.md](docs/compatibility.md) |
| Spec workspace validate / plan / apply / artifact retrieval | [docs/spec-workspace-contracts.md](docs/spec-workspace-contracts.md) |
| Geometry, CRS, geofence evaluation | [docs/geometry-analysis.md](docs/geometry-analysis.md) + [docs/geofencing.md](docs/geofencing.md) |
| Branch versioning (sessions, reconcile, post) | [docs/branch-versioning.md](docs/branch-versioning.md) |
| Cloud-native formats (PMTiles, Zarr, FlatGeobuf, GeoParquet) | [docs/cloud-native-formats.md](docs/cloud-native-formats.md) |
| Terrain (Terrain-RGB, Quantized-Mesh) and VectorTileServer | [docs/terrain-and-vector-tiles.md](docs/terrain-and-vector-tiles.md) |
| MapServer, WMS, and WMTS compatibility clients | [docs/map-wms-wmts.md](docs/map-wms-wmts.md) |
| Printing, StaticMap, temporal history, H3, and WebSocket streams | [docs/printing-static-temporal-h3-streaming.md](docs/printing-static-temporal-h3-streaming.md) |
| MCP client and `Microsoft.Extensions.AI` bridge | [docs/mcp-and-ai-tools.md](docs/mcp-and-ai-tools.md) |
| Admin alerts, webhook channels, schedules, and dataset import/export | [docs/admin-ops-automation.md](docs/admin-ops-automation.md) |
| Scene metadata + offline scene packages | [docs/scenes.md](docs/scenes.md) |
| Browser / WASM hosting | [docs/browser-wasm-support.md](docs/browser-wasm-support.md) |

For an overview diagram of the package layering, see
[docs/architecture.md](docs/architecture.md). For the full doc index, see
[docs/README.md](docs/README.md).

## Agent skills

The [inspect-process-job skill](skills/inspect-process-job/SKILL.md) helps an agent use the public .NET SDK to investigate an existing Honua geoprocessing job. For a client that discovers project skills in `.agents/skills`, run these commands from the consuming project with `sdk_checkout` set to this SDK checkout.

```bash
mkdir -p .agents/skills
cp -R "$sdk_checkout/skills/inspect-process-job" .agents/skills/
```

## Samples

Runnable console/worker samples live in [examples/](examples/README.md):

- **[GeoprocessingBufferClipConsole](examples/GeoprocessingBufferClipConsole/)** --
  real OGC buffer → layer clip with bounded execution, raw GeoJSON outputs, and
  local artifact URIs; requires a live Honua Server.

- **[AdminBootstrapConsole](examples/AdminBootstrapConsole/)** -- the canonical
  sample: bootstrap a PostGIS table with `Honua.Sdk.Admin`, enable `Grpc`
  while preserving existing protocols, verify with a bounded `Honua.Sdk.Grpc`
  query
- **[SpecPlanApplyConsole](examples/SpecPlanApplyConsole/)** -- spec validate /
  plan / apply SSE stream consumption
- **[StudioAnalysisReportConsole](examples/StudioAnalysisReportConsole/)** --
  retrieve a structured Studio analysis report and render Markdown
- **[RealtimeWorker](examples/RealtimeWorker/)** -- real-time feature stream
  worker with buffering and resume tokens
- **[RoutingGeofenceConsole](examples/RoutingGeofenceConsole/)** -- route solve
  plus geofence enter/exit/approach/depart transitions
- **[OfflineConflictConsole](examples/OfflineConflictConsole/)** -- offline
  sync conflict production, detection, and resolution strategies
- **[FieldFormConsole](examples/FieldFormConsole/)** -- field form validation
  and calculated-field evaluation
- **[Wave25GeospatialShowcase](examples/Wave25GeospatialShowcase/)** --
  self-contained, zero-server walkthrough of branch versioning, PMTiles/Zarr/FlatGeobuf/GeoParquet,
  Terrain-RGB/Quantized-Mesh, VectorTileServer, MapServer/WMS/WMTS, printing,
  StaticMap, temporal history, H3 aggregation, and WebSocket stream setup
- **[AdminOpsAndMcpConsole](examples/AdminOpsAndMcpConsole/)** --
  self-contained, zero-server walkthrough of `IHonuaMcpClient` +
  `Microsoft.Extensions.AI` `AsAIFunctionsAsync`, Admin alerts, webhook
  channels, scheduled workflow publications, and dataset import/export
- **[FieldDataCollection](examples/FieldDataCollection/)** -- archived MAUI
  reference assets for offline sync and map views

The deterministic end-to-end demo workflows used in CI are documented in
[docs/demo-suite.md](docs/demo-suite.md).

## Repository layout

```
src/
  Honua.Sdk/                     Umbrella meta-package: AddHonua(...) fan-out registration
  Honua.Sdk.Abstractions/        Shared feature query/edit/stream contracts + offline sync contracts (manifests, sync state, checkpoints, conflicts)
  Honua.Sdk.Offline/             Offline push/pull planner and sync engine
  Honua.Sdk.Grpc/                gRPC FeatureService + native ProcessService clients
  Honua.Sdk.Processes/           OGC API Processes REST client + shared job models
  Honua.Sdk.Geometry/            NTS/ProjNet geometry, CRS, planar analysis, geofence
  Honua.Sdk.Admin/               Admin + Catalog + Geocoding client package
  Honua.Sdk.Spec/                Spec workspace validate/plan/apply/artifact client package
  Honua.Sdk.Studio/              Console Studio analysis-report read client package
  Honua.Sdk.ConsoleShare/        Console Share access/public-link/embed-token, export/traffic, and open-data (DCAT/STAC) client package
  Honua.Sdk.Coverages/           OGC API Coverages and WCS 2.0.1 raster coverage client package
  Honua.Sdk.Arrow/               Opt-in Apache Arrow columnar streaming extensions package
  Honua.Sdk.Cog/                 Cloud-Optimized GeoTIFF (COG) managed tile client and bounded Range session
  Honua.Sdk.AI/                  Opt-in Microsoft.Extensions.AI and MCP tool adapters with safety policy
  Honua.Sdk.Cli/                 `honua doctor` and `honua forms` .NET tool
  Honua.Sdk.Field/               Field form, validation, and workflow contracts
  Honua.Sdk.GeoServices/         GeoServices FeatureServer + routing + ImageServer raster client package
  Honua.Sdk.Scenes/              Scene metadata and offline package contract client
  Honua.Sdk.OgcFeatures/         OGC API Features, OGC API Tiles, OGC API Styles, and WFS 2.0 client package
  Honua.Sdk.Catalogs/            OGC API Records + STAC catalog client package
tests/
  Honua.Sdk.*.Tests/             Unit tests per package
  Honua.Sdk.IntegrationTests/    Staging-gated read-only protocol coverage
  Honua.Sdk.Conformance.Tests/   Shared geospatial-grpc conformance fixture gate
  Honua.Sdk.BrowserSmoke[.Tests]/ Browser WASM runtime smoke harness
  DemoSuite.Tests/               Deterministic end-to-end demo workflow tests
examples/                        Runnable samples (see Samples above)
docs/                            Per-topic guides (see Documentation below)
contracts/                       Golden JSON/protobuf fixtures shared with consuming repos
third_party/geospatial-grpc/     Vendored proto input from the geospatial-grpc source of truth
```

## Documentation

- **Hosted API reference** -- a full DocFX reference for every public type and
  member. **Not published yet:** the site builds on every push, but the deploy
  steps are gated on the `DEPLOY_GITHUB_PAGES` repository variable, which is
  unset ([#292](https://github.com/honua-io/honua-sdk-dotnet/issues/292)). Build
  it locally with `docfx docs/docfx.json --serve` until that is turned on.
- **[Documentation index](docs/README.md)** -- every getting-started,
  capability, and operations guide in one place
- **[Quickstart](docs/quickstart.md)** -- 60-second hello-features, then a
  seven-step guided tour
- **[INSTALL.md](INSTALL.md)** -- feed setup, version policy, and the server
  compatibility baseline
- **[Troubleshooting](docs/troubleshooting.md)** -- concrete failure modes and
  fixes for configuration, auth, retry, browser, and compatibility issues

Operations docs: [upgrade and breaking-change policy](COMPATIBILITY.md),
[release and NuGet publishing](docs/release.md),
[server/API compatibility gates](docs/compatibility.md),
[staging integration](docs/staging-integration.md), and
[Testcontainers-backed protocol integration tests](docs/protocol-integration-tests.md).

## Related Honua projects

| Repo | What it is |
|---|---|
| [honua-server](https://github.com/honua-io/honua-server) | Flagship multi-protocol geospatial server this SDK talks to |
| [honua-console](https://github.com/honua-io/honua-console) | Web console. 2026.1 admits display-and-approve; Studio is Preview, and dashboards are not claimed. |
| [honua-sdk-js](https://github.com/honua-io/honua-sdk-js) | JavaScript/TypeScript SDKs + MCP server |
| [honua-sdk-python](https://github.com/honua-io/honua-sdk-python) | Python SDK |
| [honua-mobile](https://github.com/honua-io/honua-mobile) | .NET MAUI mobile SDK building on these packages |
| [geospatial-grpc](https://github.com/honua-io/geospatial-grpc) | Vendor-neutral gRPC protocol standard the `Honua.Sdk.Grpc` client implements |

Hosted product docs live at [honua.gitbook.io/honuaio](https://honua.gitbook.io/honuaio/).

## Contributing

This repository does not accept outside code contributions. Bug reports, feature
requests, and interoperability reports are welcome through GitHub Issues. See
[CONTRIBUTING.md](CONTRIBUTING.md) for the policy and security-reporting guidance.
The same guide documents maintainer setup, house rules and
the pull-request checklist. The build is strict
(warnings as errors, XML docs required on public members), commits follow
Conventional Commits, and the default branch is `trunk`.

## Security

Report vulnerabilities privately to <security@honua.io> — see the
[organization security policy](https://github.com/honua-io/.github/blob/main/SECURITY.md).
Please do not open public issues for security reports.

## License

[Apache 2.0](LICENSE)
