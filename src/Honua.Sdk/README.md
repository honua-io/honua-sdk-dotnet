# Honua.Sdk

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

Umbrella / meta package for the Honua .NET SDK.

Installing `Honua.Sdk` brings in 15 libraries. The `AddHonua(o => o.BaseAddress = ...)`
DI extension configures the base address, authentication, retry, timeout and
primary HTTP handler for all enabled clients. Install `Honua.Sdk.AI` and
`Honua.Sdk.Arrow` separately. `Honua.Sdk.Cli` is a separate .NET tool.

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk
```

```csharp
using Honua.Sdk;

builder.Services.AddHonua(o =>
{
    o.BaseAddress    = new Uri("https://your-honua-server");
    o.BearerToken    = jwt;                  // shared across every enabled client
    // o.BearerTokenProvider = ct => ...;   // also forwarded
});
```

After that, the common default clients (`IHonuaGrpcClient`,
`IHonuaProcessGrpcClient`, `IHonuaAdminClient`, `IHonuaCatalogClient`,
`IHonuaOgcFeaturesClient`, `IHonuaProcessesClient`, `IHonuaCogClient`,
`IHonuaGeocodingClient`, plus the shared `IHonuaFeatureQueryClient` /
`IHonuaFeatureEditClient` / `IHonuaFeatureAttachmentClient` abstractions) and
the unified `IHonuaClient` facade are available for injection. Use
`AddHonuaClient(...)` when you want the composable `IHonuaBuilder` return
value, or `HonuaClient.Create(...)` in console apps and tools without a DI host.
Opt-in modules such as WFS, FeatureStream, Temporal,
StaticMap, Printing, and ConsoleShare are available after enabling their
`Use*` flag or chaining their `IHonuaBuilder` extension.

```csharp
using Honua.Sdk;
using Microsoft.Extensions.DependencyInjection;

// Option 1: DI with composable IHonuaBuilder and IHonuaClient facade
builder.Services.AddHonuaClient(new Uri("https://your-honua-server"), o =>
{
    o.ApiKey = apiKey;
});

// Option 2: standalone disposable client without a DI host
await using HonuaClient client = HonuaClient.Create(new Uri("https://your-honua-server"), o =>
{
    o.ApiKey = apiKey;
});
IHonuaClient facade = client;
```

## Module opt-in flags

The umbrella registers the common default query, edit, admin, geocoding,
process, and COG clients by default. Flip the `Use*` flags to enable the more
situational sub-packages or to opt out of any default module:

| Flag | Default | Registers |
|---|---|---|
| `UseGrpc` | `true` | `IHonuaGrpcClient` (gRPC FeatureService) + `IHonuaProcessGrpcClient` (native ProcessService) |
| `UseAdmin` | `true` | `IHonuaAdminClient` + `IHonuaCatalogClient` (REST control plane) |
| `UseGeocoding` | `true` | `IHonuaGeocodingClient` + `IHonuaBatchGeocodingClient` |
| `UseOgcFeatures` | `true` | `IHonuaOgcFeaturesClient` |
| `UseOgcTiles` | `false` | `IHonuaOgcTilesClient` (OGC API Tiles; independent of `UseOgcFeatures`) |
| `UseProcesses` | `true` | `IHonuaProcessesClient` (OGC API Processes REST) |
| `UseCog` | `true` | `IHonuaCogClient` (Cloud-Optimized GeoTIFF managed tiles & raster access) |
| `UseWfs` | `false` | `IHonuaWfsClient` (ships inside Honua.Sdk.OgcFeatures) |
| `UseFeatureStream` | `false` | `IHonuaFeatureStreamClient` (real-time WebSocket feature streaming) |
| `UseTemporal` | `false` | `IHonuaTemporalClient` (temporal history, diff, timeline, and rollback) |
| `UseGeoServices` | `false` | `IHonuaFeatureServerClient` |
| `UseStaticMap` | `false` | `IHonuaStaticMapClient` (static map image rendering) |
| `UsePrinting` | `false` | `IHonuaPrintingClient` (PrintingTools PDF and image layout export) |
| `UsePortal` | `false` | `IHonuaPortalClient` (`/sharing/rest` Portal facade) |
| `UseRouting` | `false` | `IHonuaRoutingClient` (NAServer) |
| `UseImageServer` | `false` | ImageServer raster client + provider-neutral `IHonuaRasterDataClient` (raster metadata, coverage statistics, windowed reads) |
| `UseScenes` | `false` | `IHonuaSceneClient` |
| `UseSpec` | `false` | `IHonuaSpecClient` (validate / plan / apply / artifacts) |
| `UseStac` | `false` | `IHonuaStacClient` |
| `UseOgcRecords` | `false` | `IHonuaOgcRecordsClient` |
| `UseConsoleShare` | `false` | `IHonuaConsoleShareClient` (share detail and access policy) |
| `UseCoverages` | `false` | `IHonuaOgcCoveragesClient` + `IHonuaRasterDataClient` (OGC API Coverages) |
| `UseWcs` | `false` | `IHonuaWcsClient` + `IHonuaRasterDataClient` (OGC WCS 2.0.1) |
| `UseGeoprocessingProfile` | `false` | `IHonuaFeatureGateway` + the GeoServices FeatureServer client it routes attachments and time/having queries to |

### Geoprocessing (GP) feature profile

The workhorse gRPC `FeatureService` exposes only
`QueryFeatures`/`QueryFeaturesStream`/`ApplyEdits`: it has **no attachment RPCs**
and **no provider-neutral time-filter or grouped-statistics `having` contract**.
A GP tool that reads features over gRPC therefore used to hit
`NotSupportedException` the moment it touched media or a time-aware / summary
query.

Enable `UseGeoprocessingProfile` to register the unified `IHonuaFeatureGateway`
(plus the GeoServices FeatureServer client it needs). The gateway routes each
operation to a capable provider: attachments resolve over GeoServices even when
features stream over gRPC, and temporal / `having` queries transparently fall
back from gRPC to a time/having-capable provider. Only clients that match the
source's identifiers are used. When `FeatureSource.Protocol` is set, every request for
that source goes to that protocol: a missing client throws `HonuaConfigurationException`
and a missing capability throws `NotSupportedException`. Every feature query client also
exposes `QueryCapabilities` (`SupportsTimeFilter`, `SupportsHaving`,
`SupportsStatistics`, `SupportsGroupBy`) so a tool can pick a provider up front
instead of relying on routing.

```csharp
builder.Services.AddHonua(o =>
{
    o.BaseAddress = new Uri("https://your-honua-server");
    o.UseGeoprocessingProfile = true; // gateway + GeoServices, no NotSupportedException

    // later, in a GP tool — attachments and temporal queries just work:
    // var gateway = sp.GetRequiredService<IHonuaFeatureGateway>();
    // var media   = await gateway.ListAttachmentsAsync(listRequest);
    // var summary = await gateway.QueryAsync(temporalStatsRequest);
});
```

```csharp
builder.Services.AddHonua(o =>
{
    o.BaseAddress = new Uri("https://your-honua-server");

    // Enable everything situational the app needs:
    o.UseStac       = true;
    o.UseOgcRecords = true;
    o.UseScenes     = true;
    o.UseConsoleShare = true;

    // Or trim a default off if the app does not need it:
    o.UseGeocoding  = false;
});
```

Setting every `Use*` flag to `false` is treated as misconfiguration and throws
`HonuaConfigurationException` at registration time.

## Want narrower dependencies?

The per-package `AddHonua*` extensions remain available and unchanged. Use
them directly if you want to depend on only one (or a few) of the sub-packages
without pulling in the rest:

```bash
dotnet add package Honua.Sdk.Grpc --source honua
dotnet add package Honua.Sdk.Admin --source honua
dotnet add package Honua.Sdk.OgcFeatures --source honua
dotnet add package Honua.Sdk.Processes --source honua
dotnet add package Honua.Sdk.ConsoleShare --source honua
```

```csharp
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.ConsoleShare.Extensions;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.Processes.Extensions;

builder.Services.AddHonuaGrpc       (o => o.BaseAddress = serverUri);
builder.Services.AddHonuaAdmin      (o => o.BaseAddress = serverUri);
builder.Services.AddHonuaOgcFeatures(o => o.BaseAddress = serverUri);
builder.Services.AddHonuaProcesses  (o => o.BaseAddress = serverUri);
builder.Services.AddHonuaConsoleShare(o => o.BaseAddress = serverUri);
```

The umbrella is purely a build-time aggregator. It does not duplicate any of
the code that lives in a sub-package — it just calls into them.

See the [repo README](https://github.com/honua-io/honua-sdk-dotnet) and
[INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md)
for the full catalog of packages and the per-package guides.
