---
type: guide
title: "Install the SDK and make your first call"
description: "Two paths: a 60-second single-package hello, and a seven-step tour registering every client through dependency injection."
resource: "https://www.nuget.org/packages/Honua.Sdk/"
tags: [quickstart, dotnet, dependency-injection]
---
# Quickstart

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

This page has two paths:

- [60-second hello-features](#60-second-hello-features) — one package, one
  client, one call. Use this if you just want to confirm the SDK talks to
  your server.
- [Full quickstart (7 steps, ~10 minutes)](#full-quickstart-seven-steps) —
  gRPC, Admin, the catalogs, Geocoding, WFS and OGC API Features through the
  shared abstraction, all registered once through dependency injection. Use
  this if you want a guided tour of the SDK.

Every code block on this page is a complete file or a complete command. Copy
it as it is; nothing needs splicing into an earlier file.

## Prerequisites

- The [.NET 11 SDK](https://dotnet.microsoft.com/download).
- A running Honua server. If you do not have one, the
  [honua-server quickstart](https://github.com/honua-io/honua-server/blob/trunk/docs/get-started/quickstart.md)
  brings one up with Docker Compose in a few minutes. The server serves its HTTP protocols on one
  port and gRPC as HTTP/2 cleartext on another (the quickstart defaults are **18080** and
  **18081**; the separate development Compose stack uses 8080 and 8081). Pointing a gRPC client at
  the HTTP port fails at runtime with `HTTP_1_1_REQUIRED`.
  A deployment served over HTTPS (such as the standard cloud install) has no separate native
  gRPC port: its edge carries gRPC-Web only. Use its HTTPS URL for both addresses; the SDK picks
  gRPC-Web for `https` addresses automatically (see
  [gRPC transports](native-data-paths.md#grpc-transports)).
- A published feature layer to query. If you have none yet,
  [Publish your first dataset](https://github.com/honua-io/honua-server/blob/trunk/docs/get-started/first-dataset.md)
  publishes one. The publish response carries the layer's `serviceName`, its `serviceLayerIndex`
  (how gRPC and FeatureServer address the layer within its service, counted from 0) and its
  `storageLayerId` (its OGC API Features collection id).
- An admin API key for that server. On a server you started with the honua-server quickstart, the
  admin password it generated (the `secrets/honua_admin_password` file in that install directory)
  is accepted as the admin key. On the development Compose stack it is `HONUA_ADMIN_PASSWORD` in
  that stack's `.env`.

## Before you start: point the samples at your server

The samples read your server's addresses, the key and the layer from environment variables, so
nothing on this page needs editing. Set them in the terminal you run the samples from, replacing
the `<...>` values with your own (and the ports, if your server does not use the defaults):

```bash
export HONUA_URL="http://localhost:18080"        # the server's HTTP address
export HONUA_GRPC_URL="http://localhost:18081"   # the server's gRPC (HTTP/2 cleartext) address
export HONUA_API_KEY="<your-api-key>"            # an admin API key
export HONUA_SERVICE_ID="<your-service-id>"      # the serviceName of a published layer
export HONUA_LAYER_INDEX="<your-layer-index>"    # that layer's serviceLayerIndex (from 0 within the service)
export HONUA_COLLECTION_ID="<your-layer-id>"     # that layer's storageLayerId, its OGC API Features collection id
```

For a deployment served over HTTPS, set both addresses to its URL:

```bash
export HONUA_URL="https://honua.example.com"
export HONUA_GRPC_URL="https://honua.example.com"   # reached over gRPC-Web
```

The SDK sends an API key only over HTTPS, with one exception: `localhost`/loopback addresses for
local development.

## 60-second hello-features

Single package, single async call — no DI host boilerplate required:

```bash
dotnet new console -o HonuaHello
dotnet add HonuaHello package Honua.Sdk
```

An unversioned `dotnet add package` resolves to the newest stable release on nuget.org (the
current one is in the [README status table](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)); pin `--version` when you want a
later release not to change what you built against. Prereleases are on GitHub Packages only - see
[INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md#prereleases-and-the-github-packages-mirror).

Replace `HonuaHello/Program.cs` with:

<!-- doc-run: file=HonuaHello/Program.cs -->
```csharp
using Honua.Sdk;
using Honua.Sdk.Abstractions.Features;

await using var honua = HonuaClient.Create(new Uri(Env("HONUA_URL")), o =>
{
    o.GrpcBaseAddress = new Uri(Env("HONUA_GRPC_URL"));
    o.ApiKey = Env("HONUA_API_KEY");
});

var page = await honua.Layer(Env("HONUA_SERVICE_ID"), int.Parse(Env("HONUA_LAYER_INDEX")))
    .QueryAsync(new SourceQuery { Limit = 5 });

Console.WriteLine($"Got {page.Features.Count} features.");

static string Env(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");
```

```bash
dotnet run --project HonuaHello
```

It prints how many features came back (at most 5). That's the whole "is the SDK working?" path. If
you want auth, paging, edits, scenes, or the cross-protocol abstraction, continue below.

---

### Open a layer from the publish response

When you have a `PublishedLayerSummary`, pass it to `honua.Layer` or
`honua.Sources.Layer`. Both use `ServiceName` and the zero-based
`ServiceLayerIndex`. A layer with storage ID 37 at index 0 in `parks` is
addressed as `parks/0`. If an older server omits the index, resolve it
from service metadata before calling `Layer`.

```csharp
using Honua.Sdk.Abstractions.Features;

var source = honua.Layer(published);
var ids = await source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true, Limit = 25 });
Console.WriteLine($"Read {ids.ObjectIds.Count} IDs.");
```

`QueryAllAsync` applies `Offset` once and `Limit` across pages. A zero limit
returns immediately. For gRPC and GeoServices, read `ObjectIds` for IDs-only
queries, `NumberMatched` for counts and `Extent` for bounds. `NumberReturned`
counts feature rows. For OGC API Features and WFS, `IncludeGeometry = false` removes
geometry from projected records even if the server includes it in the response.

## Full quickstart (seven steps)

## What You'll Build

A .NET console app that registers every Honua client once, then, one step at a time, queries
features over gRPC, lists services through the Admin REST API, searches the catalog, OGC API
Records and STAC metadata, forward-geocodes an address, queries WFS 2.0, and queries OGC API
Features through the shared abstraction.

Each step replaces `Program.cs` with a short program for that step, so every step runs on its
own. The client registration lives in one file, `HonuaHost.cs`, that every step shares.

## Step 1: Create project and install (30 seconds)

Run this from the same directory as the hello project (not inside it):

```bash
dotnet new console -o HonuaDemo
cd HonuaDemo

# The umbrella package brings in every Honua.Sdk.* client this quickstart uses.
dotnet add package Honua.Sdk

# Generic Host for dependency injection
dotnet add package Microsoft.Extensions.Hosting
```

> Want fewer dependencies? Instead of `Honua.Sdk`, add only the packages a step uses:
> `Honua.Sdk.Grpc` (step 3), `Honua.Sdk.Admin` (steps 2, 4 and 5), `Honua.Sdk.Catalogs`
> (step 4), `Honua.Sdk.OgcFeatures` (steps 6 and 7) and `Honua.Sdk.Abstractions` (step 7), and
> register them one by one as shown in
> [Register clients one by one](#register-clients-one-by-one-instead). The full package catalog is
> in [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

## Step 2: Register the clients with DI (60 seconds)

Create `HonuaHost.cs`. The **umbrella** `AddHonua` registration from the `Honua.Sdk` package
configures every enabled sub-package with a shared base address, auth, and retry / timeout policy.
Defaults register the core gRPC, Admin + Catalog, Geocoding, OGC API Features, OGC API
Processes, and COG clients; `Use*` flags opt in to the more situational ones (Wfs, Scenes, Spec,
ConsoleShare, Stac, OgcRecords, GeoServices, Routing, ImageServer, and more). This
quickstart turns on OGC API Records and STAC for step 4 and WFS 2.0 for step 6.

<!-- doc-run: file=HonuaHost.cs -->
```csharp
using Honua.Sdk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>Registers the Honua clients once; each step's Program.cs resolves the ones it uses.</summary>
public static class HonuaHost
{
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);   // keep per-request logs out of the output

        builder.Services.AddHonua(o =>
        {
            o.BaseAddress = new Uri(Env("HONUA_URL"));
            // Locally gRPC has its own HTTP/2 cleartext port; over HTTPS it shares the server URL (gRPC-Web).
            o.GrpcBaseAddress = new Uri(Env("HONUA_GRPC_URL"));
            o.ApiKey = Env("HONUA_API_KEY");
            o.UseOgcRecords = true;   // step 4
            o.UseStac = true;         // step 4
            o.UseWfs = true;          // step 6
        });

        return builder.Build();
    }

    public static string Env(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");
}
```

Then replace `Program.cs` with a first call: the Admin client's compatibility check, which every
app should run before relying on the server.

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Admin;
using Microsoft.Extensions.DependencyInjection;

using var host = HonuaHost.Build(args);
var admin = host.Services.GetRequiredService<IHonuaAdminClient>();

var compatibility = await admin.CheckCompatibilityAsync();
Console.WriteLine($"Server supported by this SDK: {compatibility.IsSupported}");
if (!compatibility.IsSupported)
{
    Console.WriteLine(compatibility.UnsupportedReason);
}
```

```bash
dotnet run
```

On a supported server it prints:

<!-- doc-run: output -->
```text
Server supported by this SDK: True
```

## Step 3: Query features over gRPC (60 seconds)

Replace `Program.cs` to query your layer, printing each feature's attributes. `Where = "1=1"`
returns every row; narrow it with your own fields, for example `"status = 'open'"`.

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;
using Microsoft.Extensions.DependencyInjection;
using static HonuaHost;

using var host = Build(args);
var grpc = host.Services.GetRequiredService<IHonuaGrpcClient>();

var response = await grpc.QueryFeaturesAsync(new QueryFeaturesRequest
{
    ServiceId = Env("HONUA_SERVICE_ID"),
    LayerId = int.Parse(Env("HONUA_LAYER_INDEX")),
    Where = "1=1",
    IncludeGeometry = true,
    Limit = 5,
});

Console.WriteLine($"Returned {response.Features.Count} features (geometry type: {response.GeometryType})");
foreach (var feature in response.Features)
{
    Console.WriteLine($"  [{feature.Id}] " +
        string.Join(", ", feature.Attributes.Select(a => $"{a.Key}={a.Value}")));
}
```

```bash
dotnet run
```

It prints the number of features, the layer's geometry type, and one line of attributes per
feature (at most 5).

## Step 4: Use the Admin client and the catalogs (60 seconds)

List the server's services and read one service's settings through the Admin REST API:

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Admin;
using Microsoft.Extensions.DependencyInjection;
using static HonuaHost;

using var host = Build(args);
var admin = host.Services.GetRequiredService<IHonuaAdminClient>();

var services = await admin.ListServicesAsync();
foreach (var svc in services)
{
    Console.WriteLine($"  {svc.ServiceName} " +
                      $"({svc.LayerCount} layers, " +
                      $"protocols: {string.Join(", ", svc.EnabledProtocols ?? [])})");
}

var settings = await admin.GetServiceSettingsAsync(Env("HONUA_SERVICE_ID"));
Console.WriteLine($"Service '{settings.ServiceName}' details retrieved.");
```

```bash
dotnet run
```

For richer non-display catalog discovery, use `IHonuaCatalogClient` from
`Honua.Sdk.Admin.Catalog`. `AddHonuaAdmin` (and so `AddHonua`) registers it automatically, and
`AddHonuaCatalog` is available when an app only needs discovery:

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Admin.Catalog; // CatalogQueryOptions, CatalogItemKind, IHonuaCatalogClient
using Microsoft.Extensions.DependencyInjection;

using var host = HonuaHost.Build(args);
var catalogClient = host.Services.GetRequiredService<IHonuaCatalogClient>();

var catalog = await catalogClient.SearchAsync(new CatalogQueryOptions
{
    Kinds = [CatalogItemKind.Layer],
    ServiceTypes = ["FeatureServer"],
    Limit = 10,
});

Console.WriteLine($"{catalog.TotalCount} layers");
foreach (var item in catalog.Items)
{
    Console.WriteLine($"  {item.ServiceName}/{item.LayerId}: {item.Name}");
}
```

```bash
dotnet run
```

It prints the layer count and one line per layer (`serviceName/layerId: name`).

Use `IHonuaOgcRecordsClient` when the server exposes the public OGC API Records catalog and the
caller should discover standards-facing metadata records instead of operator/control-plane
inventory. It is in the `Honua.Sdk.Catalogs` package, which `Honua.Sdk` already brings in, and
`HonuaHost` turned it on with `UseOgcRecords` (on its own it is `AddHonuaOgcRecords`). This
searches each record collection for your service:

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Records.Models;
using Microsoft.Extensions.DependencyInjection;
using static HonuaHost;

using var host = Build(args);
var recordsClient = host.Services.GetRequiredService<IHonuaOgcRecordsClient>();

foreach (var collection in await recordsClient.ListCollectionsAsync())
{
    var records = await recordsClient.SearchAsync(
        collection.Id,
        new OgcRecordsQuery
        {
            Query = Env("HONUA_SERVICE_ID"),
            Limit = 10
        });

    Console.WriteLine($"{collection.Id}: {records.Records?.Count ?? 0} records match");
}
```

```bash
dotnet run
```

Use `IHonuaStacClient` when the caller needs STAC catalog, collection, item, and asset search
semantics instead of Records metadata records. `HonuaHost` turned it on with `UseStac` (on its
own it is `AddHonuaStac`):

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Models;
using Microsoft.Extensions.DependencyInjection;

using var host = HonuaHost.Build(args);
var stacClient = host.Services.GetRequiredService<IHonuaStacClient>();

var collections = await stacClient.ListCollectionsAsync();
Console.WriteLine($"{collections.Count} STAC collections");

// Narrow the search with Collections, Bbox and Datetime, for example
// Bbox = [-158.4, 21.2, -157.6, 21.9] and Datetime = "2026-05-01T00:00:00Z/..".
var stacItems = await stacClient.SearchAsync(new StacSearchQuery { Limit = 10 });
foreach (var item in stacItems.Features ?? [])
{
    Console.WriteLine($"  {item.Collection}/{item.Id}");
}
```

```bash
dotnet run
```

## Step 5: Add geocoding (60 seconds)

Forward-geocode an address. This needs a geocoding provider configured on the server; the
candidates and scores come from that provider.

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Admin.Geocoding;
using Microsoft.Extensions.DependencyInjection;

using var host = HonuaHost.Build(args);
var geocodingClient = host.Services.GetRequiredService<IHonuaGeocodingClient>();

var candidates = await geocodingClient.ForwardGeocodeAsync(
    "1600 Pennsylvania Ave NW, Washington, DC",
    new ForwardGeocodeOptions
    {
        MaxResults = 3,
        Location = new GeocodePoint(-77.0365, 38.8977)
    });

foreach (var result in candidates)
{
    Console.WriteLine($"  {result.Address}");
    Console.WriteLine($"    lat={result.Latitude:F6}, lon={result.Longitude:F6}, " +
                      $"score={result.Score}");
}
```

```bash
dotnet run
```

For batch geocoding with partial-failure details, resolve `IHonuaBatchGeocodingClient` or cast
the default client and call `BatchGeocodeDetailedAsync`.

## Step 6: Query via WFS 2.0 (60 seconds)

Query features using the OGC WFS protocol: read the capabilities, then fetch three features of
the first feature type.

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Microsoft.Extensions.DependencyInjection;

using var host = HonuaHost.Build(args);
var wfsClient = host.Services.GetRequiredService<IHonuaWfsClient>();

var caps = await wfsClient.GetCapabilitiesAsync();
Console.WriteLine($"WFS {caps.Version}: {caps.FeatureTypes.Count} feature types");

var wfsResult = await wfsClient.GetFeaturesAsync(new GetFeaturesRequest
{
    TypeNames = caps.FeatureTypes[0].Name,
    Count = 3,
});

foreach (var feature in wfsResult.Features)
{
    Console.WriteLine($"  {feature.Id}");
}
```

```bash
dotnet run
```

## Step 7: Query through the shared abstraction

Every read/query protocol client also registers `IHonuaFeatureQueryClient`. Resolve
`IEnumerable<IHonuaFeatureQueryClient>` when application code should switch providers without
changing query code. Honua serves each published layer as the OGC API Features collection whose
id is the layer's `storageLayerId`.

> **Both namespaces declare `QueryFeaturesRequest`.** It is in `Honua.Sdk.Grpc.Models` and in
> `Honua.Sdk.Abstractions.Features`, so a file that imports both gets `CS0104: ambiguous
> reference`. This step uses only the abstraction; if you combine it with step 3's gRPC code,
> pin the one you mean:
> `using QueryFeaturesRequest = Honua.Sdk.Grpc.Models.QueryFeaturesRequest;`

<!-- doc-run: file=Program.cs -->
```csharp
using Honua.Sdk.Abstractions.Features;
using Microsoft.Extensions.DependencyInjection;
using static HonuaHost;

using var host = Build(args);
var featureQueryClients = host.Services.GetServices<IHonuaFeatureQueryClient>();

var ogc = featureQueryClients.Single(c => c.ProviderName == "ogc-features");
var page = await ogc.QueryAsync(new FeatureQueryRequest
{
    Source = new FeatureSource { CollectionId = Env("HONUA_COLLECTION_ID") },
    Limit = 3,
});

foreach (var feature in page.Features)
{
    Console.WriteLine($"  {feature.Id}");
}

// To keep provider-specific source identifiers out of call sites, wrap the
// selected client in a source descriptor.
var source = new HonuaSource(
    new SourceDescriptor
    {
        Id = Env("HONUA_SERVICE_ID"),
        Protocol = FeatureProtocolIds.OgcFeatures,
        Locator = new SourceLocator { CollectionId = Env("HONUA_COLLECTION_ID") }
    },
    ogc,
    editClient: ogc as IHonuaFeatureEditClient,
    nativeClient: ogc);

var ids = await source.QueryObjectIdsAsync(new SourceQuery { Limit = 3 });
Console.WriteLine($"Object ids: {string.Join(", ", ids)}");
```

```bash
dotnet run
```

Filters work the same way through either form: set `Filter` (or `Where` on a `SourceQuery`) with
`FilterLanguage = FeatureFilterLanguage.Cql2Text`, for example `"status = 'open'"` on a layer that
has a `status` field.

## Register clients one by one instead

The per-package `AddHonua*` extensions still work unchanged. Use them when you want strict,
narrow control over which sub-packages register. This `HonuaHost.cs` replaces the umbrella
registration from step 2, and every step above runs unchanged with it:

<!-- doc-run: file=HonuaHost.cs -->
```csharp
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Catalogs.Records.Extensions;
using Honua.Sdk.Catalogs.Stac.Extensions;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>Registers the Honua clients once; each step's Program.cs resolves the ones it uses.</summary>
public static class HonuaHost
{
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        var serverUri = new Uri(Env("HONUA_URL"));
        var apiKey = Env("HONUA_API_KEY");

        // gRPC -- feature queries and native ProcessService jobs, on the gRPC port.
        builder.Services.AddHonuaGrpc(o => { o.BaseAddress = new Uri(Env("HONUA_GRPC_URL")); o.ApiKey = apiKey; });

        // Admin REST -- service management. Registers IHonuaCatalogClient too.
        builder.Services.AddHonuaAdmin(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });

        // Geocoding -- shares the Admin base address and auth.
        builder.Services.AddHonuaGeocoding(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });

        // OGC API Records and STAC catalogs.
        builder.Services.AddHonuaOgcRecords(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
        builder.Services.AddHonuaStac(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });

        // WFS 2.0 and OGC API Features.
        builder.Services.AddHonuaWfs(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });
        builder.Services.AddHonuaOgcFeatures(o => { o.BaseAddress = serverUri; o.ApiKey = apiKey; });

        return builder.Build();
    }

    public static string Env(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name} first.");
}
```

Run the current step again to check it:

```bash
dotnet run
```

## What's Next

- **[Admin Bootstrap Console](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/AdminBootstrapConsole)** -- the
  canonical sample app for this repo's operator/bootstrap flow; bootstrap a
  PostGIS table with `Honua.Sdk.Admin`, requiring geometry metadata and a
  single primary key; reuse or publish the layer safely, preserve existing
  protocols while enabling `Grpc`, and verify the published layer with a
  bounded query
- **[Staging Integration Guide](staging-integration.md)** -- required staging
  environment variables, CI evidence artifacts, and troubleshooting for the
  read-only staging suite
- **[Source facade](source-facade.md)** -- source descriptors, protocol
  aliases, capabilities, and native protocol escape hatches
- **[INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md)** -- package sources, GitHub Packages setup,
  and version policy
- **[Field Form Console](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/FieldFormConsole)** -- form validation
  and calculated fields using the current SDK
- **[Offline Conflict Console](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/OfflineConflictConsole)** --
  producing, detecting, and resolving offline sync conflicts
