# Installing the Honua .NET SDK

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](docs/native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

## Packages

| Package | Description |
|---------|-------------|
| `Honua.Sdk` | **Umbrella / meta** -- one install + one `AddHonua(o => o.BaseAddress = ...)` registers every enabled sub-package. Recommended starting point. The narrower per-package facades below remain available unchanged. |
| `Honua.Sdk.Abstractions` | Shared feature query/edit/stream abstractions implemented by provider-specific clients, Console shell/route/environment contracts, and browser-safe offline sync contracts (manifests, sync state, checkpoints, conflicts, storage) |
| `Honua.Sdk.Offline` | Provider-neutral offline push/pull planner and sync engine over the shared feature abstractions |
| `Honua.Sdk.Admin` | Admin client for managing services, layers, connections, styles, metadata, roles, users, alerts, observability, feature-event replay, and streaming subscriber operations. Also exposes Catalog discovery (`IHonuaCatalogClient`, `AddHonuaCatalog`) and Geocoding (`IHonuaGeocodingClient`, `AddHonuaGeocoding`) using the same options/auth handler. |
| `Honua.Sdk.Processes` | OGC API Processes REST client for process discovery, async job submission, polling, dismissal, results, and shared job models |
| `Honua.Sdk.Spec` | Spec workspace client for validate, plan, apply stream, cancel, and cached artifact retrieval |
| `Honua.Sdk.Studio` | **Preview.** Console Studio analysis-report read client -- retrieve the structured report envelope and render Markdown/HTML for completed jobs. Studio is not a 2026.1 GA surface. |
| `Honua.Sdk.ConsoleShare` | Console Share clients -- read share detail, update access, validate dependency closure, manage public-link / embed-token lifecycle, drive scheduled exports and traffic, and publish open-data (DCAT / STAC) |
| `Honua.Sdk.Coverages` | OGC API Coverages and WCS 2.0.1 raster coverage client (`IHonuaOgcCoveragesClient`, `IHonuaWcsClient`, `IHonuaRasterDataClient`) |
| `Honua.Sdk.Arrow` | Opt-in Apache Arrow columnar streaming extensions (`HonuaArrowStreamReader`, `GetItemsArrowBatchesAsync`, `QueryArrowBatchesAsync`) |
| `Honua.Sdk.Cog` | Cloud-Optimized GeoTIFF (COG) managed tile client and bounded HTTP Range session (`IHonuaCogClient`, `HonuaCogSession`, `IHonuaRasterDataClient`) |
| `Honua.Sdk.AI` | Opt-in NativeAOT-compatible `Microsoft.Extensions.AI` (`AIFunction`) and MCP tool adapters with `HonuaAgentSafetyPolicy` |
| `Honua.Sdk.Field` | Field form, validation, calculated field, duplicate detection, and record workflow contracts |
| `Honua.Sdk.Grpc` | gRPC client for `FeatureService` queries/edits and native `ProcessService` job lifecycle access |
| `Honua.Sdk.Geometry` | NTS/ProjNet-backed geometry conversion, spatial references, projection, planar analysis, and geofence evaluation |
| `Honua.Sdk.GeoServices` | GeoServices FeatureServer read/query/edit client. Also exposes NAServer Routing (`IHonuaRoutingClient`, `AddHonuaRouting`) and the ImageServer raster client (`IHonuaRasterDataClient`, `AddHonuaImageServer` -- raster metadata, coverage statistics, windowed reads) using the same options/auth handler. |
| `Honua.Sdk.Scenes` | Scene metadata, endpoint resolution, and offline scene package contracts |
| `Honua.Sdk.OgcFeatures` | OGC API Features read/query client plus WFS 2.0 read surface (GetCapabilities, GetFeature, DescribeFeatureType) |
| `Honua.Sdk.Catalogs` | OGC API Records + STAC catalog client (landing pages, conformance, collections, item / record search and paging) |
| `Honua.Sdk.Cli` | Global .NET tool providing the support-safe, schema-pinned `honua doctor` diagnostic emitter and read-only replay |

## Prerequisites

- .NET 11.0 SDK or later
- A running Honua Server instance
- For the runnable samples below: a project to add the packages to (`dotnet new console`), a
  published feature layer, and an admin API key. The samples read them from the environment
  variables described under [Quick Start](#quick-start).

## Install

Every `Honua.Sdk*` package is on [nuget.org](https://www.nuget.org/packages/Honua.Sdk/)
and installs anonymously. No feed, no token, no package-source mapping:

```bash
# Umbrella / meta - easiest single install
dotnet add package Honua.Sdk

# Or pick narrower packages individually:
dotnet add package Honua.Sdk.Abstractions
dotnet add package Honua.Sdk.Offline
dotnet add package Honua.Sdk.Grpc
dotnet add package Honua.Sdk.Geometry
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
dotnet add package Honua.Sdk.GeoServices
dotnet add package Honua.Sdk.Scenes
dotnet add package Honua.Sdk.OgcFeatures
dotnet add package Honua.Sdk.Catalogs
```

The CLI is a .NET tool:

```bash
dotnet tool install --global Honua.Sdk.Cli
honua doctor --help
```

All SDK packages share one package version from `Directory.Build.props`, so an
unversioned add resolves them consistently. Release tags are
`dotnet-sdk-v<PackageVersion>`; see [Release and NuGet Publishing](docs/release.md)
for the publish workflow and versioning rules.

## Prereleases, and the GitHub Packages mirror

Stable releases publish to both nuget.org and GitHub Packages. **Prereleases go
to GitHub Packages only**, so that is the one case where the authenticated feed
is necessary.

The GitHub Packages NuGet endpoint requires authentication even for public
packages, and accepts only a **classic** personal access token with the
`read:packages` scope - fine-grained tokens are rejected:

Replace `<your-github-username>` with your GitHub user name and `<your-classic-pat>` with a
classic token you create under GitHub **Settings → Developer settings → Personal access tokens
(classic)** with only the `read:packages` scope:

<!-- doc-run: skip reason="prerelease-only channel: needs the reader's own GitHub classic PAT, and installs a prerelease that no release pins; a release reader installs the stable packages from nuget.org with the Install block above" -->
```bash
dotnet nuget add source "https://nuget.pkg.github.com/honua-io/index.json" \
  --name honua \
  --username <your-github-username> \
  --password <your-classic-pat> \
  --store-password-in-clear-text

dotnet add package Honua.Sdk --prerelease \
  --source https://nuget.pkg.github.com/honua-io/index.json
```

`--store-password-in-clear-text` is required on Linux and macOS, where NuGet
cannot encrypt stored passwords; it writes the PAT into your user-level
`NuGet.config` in plain text. Keep the token scoped to `read:packages`, and on
shared or CI machines prefer an environment-substituted `NuGet.config` beside
your solution. Pass the full feed URL rather than a `--name honua` alias: the
alias can degrade to a filesystem-path lookup (`NU1301`) within a session, and
the failure reads as though the package does not exist.

Dry runs publish to neither feed; their artifacts are attached to the
corresponding GitHub Actions run.

## Quick Start

The samples on this page are complete `Program.cs` files for a console project that has the
packages above. They use the .NET Generic Host:

```bash
dotnet add package Microsoft.Extensions.Hosting
```

They read your server's addresses, an admin API key and a published layer from environment
variables. Set them first, replacing the `<...>` values (the
[quickstart](docs/quickstart.md#before-you-start-point-the-samples-at-your-server) explains where
each value comes from):

```bash
export HONUA_URL="http://localhost:8080"        # the server's HTTP address
export HONUA_GRPC_URL="http://localhost:8081"   # the server's gRPC (HTTP/2 cleartext) address
export HONUA_API_KEY="<your-api-key>"           # an admin API key
export HONUA_SERVICE_ID="<your-service-id>"     # the serviceName of a published layer
export HONUA_LAYER_ID="<your-layer-id>"         # that layer's layerId (a number)
```

Register the gRPC client in DI and use it from a service of your own:

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Grpc.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

// Register in DI. gRPC has its own (HTTP/2 cleartext) address.
builder.Services.AddHonuaGrpc(options =>
{
    options.BaseAddress = new Uri(Env("HONUA_GRPC_URL"));
    options.ApiKey = Env("HONUA_API_KEY");
});
builder.Services.AddTransient<MyService>();

using var host = builder.Build();

var features = await host.Services.GetRequiredService<MyService>()
    .GetFeaturesAsync(Env("HONUA_SERVICE_ID"), int.Parse(Env("HONUA_LAYER_ID")));
Console.WriteLine($"Got {features.Count} features.");

static string Env(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");

// Use in a service
public class MyService(IHonuaGrpcClient client)
{
    public async Task<IReadOnlyList<Feature>> GetFeaturesAsync(string serviceId, int layerId)
    {
        var response = await client.QueryFeaturesAsync(new QueryFeaturesRequest
        {
            ServiceId = serviceId,
            LayerId = layerId,
            ReturnGeometry = true,
        });

        return response.Features;
    }
}
```

```bash
dotnet run
```

## Version Policy

- **Stable** (`1.0.0+`): All releases from `1.0.0` onward are stable and
  follow [Semantic Versioning](https://semver.org/). Breaking changes are
  gated behind a major version bump.
- **Pre-1.0 history**: Releases prior to `1.0.0` shipped as `0.1.x-alpha.*`
  on GitHub Packages and are retained for historical reference only. New
  consumers should track `1.0.0` or later.

Major versions are coordinated across all Honua SDKs.

## Server Compatibility Baseline

`Honua.Sdk.Admin` currently requires Honua Server
`HonuaAdminCompatibility.MinimumSupportedServerVersion` or newer. Release channels,
including `nightly`, are advisory and do not determine compatibility. `CheckCompatibilityAsync()`
evaluates that server against `GET /api/v1/admin/capabilities`, including
control-plane API major `1` and base path `/api/v1/admin`, and also surfaces
coarse feature flags for metadata and manifest workflows.

Typical startup flow:

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddHonuaAdmin(o =>
{
    o.BaseAddress = new Uri(Env("HONUA_URL"));
    o.ApiKey = Env("HONUA_API_KEY");
});

using var host = builder.Build();
var adminClient = host.Services.GetRequiredService<IHonuaAdminClient>();

var compatibility = await adminClient.CheckCompatibilityAsync();

if (!compatibility.IsSupported)
{
    throw new InvalidOperationException(
        compatibility.UnsupportedReason ??
        "The connected Honua Server is not supported by this SDK.");
}

Console.WriteLine("The connected Honua Server is supported by this SDK.");

if (compatibility.Features.ManifestExport)
{
    var manifest = await adminClient.GetManifestAsync();
}

static string Env(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");
```

```bash
dotnet run
```

On a supported server it prints:

<!-- doc-run: output -->
```text
The connected Honua Server is supported by this SDK.
```

The same compatibility gate is the first remote step in the
[Admin Bootstrap Console](examples/AdminBootstrapConsole/README.md) sample
before any connection, publish, or service mutation.

Use `GetCapabilitiesAsync()` directly when you need the raw compatibility
metadata, including `releaseChannel`, `metadataSchemas`, and the
`manifestDryRun` / `manifestPrune` feature flags.

See [docs/compatibility.md](docs/compatibility.md) for the full server matrix
and the CI package API compatibility gate used before publish.

## Authentication Transport

When `ApiKey`, `BearerToken`, `ApiKeyProvider`, or `BearerTokenProvider` is
configured on any SDK client, the SDK only sends those credentials over HTTPS.
The only HTTP exception is loopback / `localhost` for local development, which
is the path used by the admin bootstrap sample against local Docker Compose
defaults.

Use credential providers for refresh, revocation, and key rotation. This sample reads the key
through a small key store of its own; an OIDC app sets `BearerTokenProvider` the same way, for
example `o.BearerTokenProvider = ct => tokenCache.GetAccessTokenAsync(ct);`:

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.SetMinimumLevel(LogLevel.Warning);

var keyStore = new KeyStore();
builder.Services.AddHonuaAdmin(o =>
{
    o.BaseAddress = new Uri(Environment.GetEnvironmentVariable("HONUA_URL")!);
    o.ApiKeyProvider = ct => keyStore.GetCurrentKeyAsync(ct);
});

using var host = builder.Build();
var compatibility = await host.Services.GetRequiredService<IHonuaAdminClient>().CheckCompatibilityAsync();
Console.WriteLine($"Server supported by this SDK: {compatibility.IsSupported}");

// Stands in for your application's secure store; the provider runs before every request,
// so a rotated key is picked up without restarting.
public sealed class KeyStore
{
    public Task<string?> GetCurrentKeyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Environment.GetEnvironmentVariable("HONUA_API_KEY"));
}
```

```bash
dotnet run
```

Providers run before each request or RPC. Returning null or an empty string
omits the credential header. Store secrets in your application-owned secure
store and see [docs/authentication.md](docs/authentication.md) for storage,
failure, and retry behavior.
