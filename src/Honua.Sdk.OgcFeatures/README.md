# Honua.Sdk.OgcFeatures

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

REST client for the Honua OGC API Features endpoint: landing page, conformance,
collections, JSON-Schema queryables, items with CQL2 filtering, automatic next-link
paging, and raw responses for non-JSON encodings such as GML, CSV, or HTML.

Also ships the **WFS 2.0 read/query** surface under
`Honua.Sdk.OgcFeatures.Wfs.*`: `IHonuaWfsClient` / `HonuaWfsClient`,
`AddHonuaWfs(...)`, `HonuaWfsClientOptions`, `WfsJsonContext`, and the
parsing pipeline for GetCapabilities, DescribeFeatureType, and GetFeature
(GeoJSON).

And the **OGC API – Styles** surface under `Honua.Sdk.OgcFeatures.Styles.*`:
`IHonuaOgcStylesClient` / `HonuaOgcStylesClient` keyed by `styleId` over
`/ogc/styles` (ADR-0048) — list styles, get a content-negotiated stylesheet
(MapLibre default, or derived SLD 1.0/1.1), read style metadata, and update a
style's MapLibre stylesheet. This is the canonical styles surface; the per-layer
`IHonuaAdminStylesClient` (keyed by `layerId`) is **deprecated** and retained
only as a back-compat alias for editing a layer's default style. Registered
alongside the features client via `AddHonuaOgcFeatures(...)`.

And the **OGC API – Tiles** surface under `Honua.Sdk.OgcFeatures.Tiles.*`:
`IHonuaOgcTilesClient` / `HonuaOgcTilesClient` over `/ogc/tiles`. It lists a
collection's tilesets and fetches one tile as a Mapbox vector tile (the default;
no `f` parameter) or as PNG (`f=png`). HTTP 204 is an empty tile
(`OgcTile.IsEmpty`), not an error. Register it on its own with
`AddHonuaOgcTiles(...)`, or through `AddHonua` with `UseOgcTiles` (default
`true`). It shares the OGC features options and auth handler and does not
require `UseOgcFeatures`.

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.OgcFeatures/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.OgcFeatures
```

## Quick usage

```csharp
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaOgcFeatures(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var client = provider.GetRequiredService<IHonuaOgcFeaturesClient>();

var collections = await client.ListCollectionsAsync(cancellationToken);

await foreach (var page in client.GetItemsPagesAsync(
    "buildings",
    new OgcItemsParams
    {
        Limit = 500,
        Bbox = [-105.3, 39.9, -105.1, 40.1],
        Filter = "height > 30",
        FilterLang = "cql2-text",
    },
    cancellationToken))
{
    Console.WriteLine($"Page with {page.Features?.Count ?? 0} features");
}
```

### Columnar results

**Design decision (stream-only):** `Honua.Sdk.OgcFeatures` delivers GeoParquet (`OgcFeaturesFormat.Parquet`, `f=parquet`) and GeoArrow IPC (`OgcFeaturesFormat.Arrow`, `f=arrow`) as validated raw streams via `GetItemsStreamAsync(...)` (or raw `HttpResponseMessage` via `GetItemsRawAsync(...)`) rather than decoding them into `Apache.Arrow.RecordBatch` inside the SDK. Decoding is intentionally left to the caller's chosen analytics reader (`Apache.Arrow`, `ParquetSharp`, `Parquet.Net`, `DuckDB.NET`, or direct file/object-storage streaming).

**Rationale:**
- **AOT & trim safety:** `Honua.Sdk.OgcFeatures` ships with `IsAotCompatible=true` and `IsTrimmable=true` and is gated in CI by trimmed Blazor WebAssembly publish checks (`browser-trim.yml`). `Parquet.Net` relies on runtime reflection/expression compilation that breaks trimming/AOT, while `ParquetSharp` ships glibc native C++ binaries (`ParquetSharpNative`) that cannot run in Blazor WebAssembly, musl/Alpine, or mobile runtimes.
- **Dependency weight & API stability:** Taking `Apache.Arrow` + a Parquet codec directly on `Honua.Sdk.OgcFeatures` would add multi-megabyte managed/native dependencies to every OGC Features and `Honua.Sdk` umbrella consumer and couple the SDK's SemVer public surface to third-party Arrow package major versions.
- **Zero-copy warehouse pipelines:** Callers exporting or querying warehouse tables (Snowflake, Databricks, Redshift, PostGIS) can pipe the response-owning `Stream` straight to disk, DuckDB, or their preferred Arrow/Parquet decoder without extra buffering.

`GetItemsStreamAsync` negotiates both `f=parquet`/`f=arrow` and the matching `Accept` header, maps non-2xx responses (including RFC 7807 Problem Details) to `HonuaHttpException`, and verifies that the response `Content-Type` is a Parquet or Arrow media type before returning a response-owning `Stream`.

```csharp
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;

// Stream a filtered warehouse collection as GeoParquet without buffering in memory.
await using var parquetStream = await client.GetItemsStreamAsync(
    "warehouse_parcels",
    new OgcItemsParams
    {
        Format = OgcFeaturesFormat.Parquet,
        Bbox = [-105.3, 39.9, -105.1, 40.1],
        Filter = "assessed_value > 500000",
        FilterLang = "cql2-text",
        Properties = "parcel_id,assessed_value,geometry",
    },
    cancellationToken);

await using var outputFile = File.Create("warehouse_parcels.parquet");
await parquetStream.CopyToAsync(outputFile, cancellationToken);

// Or request an Arrow IPC stream (GeoArrow) and hand it directly to Apache.Arrow / DuckDB.
await using var arrowStream = await client.GetItemsStreamAsync(
    "warehouse_parcels",
    OgcFeaturesFormat.Arrow,
    cancellationToken);
// Pass arrowStream to your Arrow IPC reader (for example Apache.Arrow.Ipc.ArrowStreamReader).
```

### WFS 2.0

```csharp
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaWfs(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var wfs = provider.GetRequiredService<IHonuaWfsClient>();
var caps = await wfs.GetCapabilitiesAsync(cancellationToken);
var page = await wfs.GetFeaturesAsync(new GetFeaturesRequest
{
    TypeNames = caps.FeatureTypes[0].Name,
    Count = 50,
}, cancellationToken);
```

### OGC API – Styles

```csharp
using Honua.Sdk.OgcFeatures.Extensions;
using Honua.Sdk.OgcFeatures.Styles;
using Honua.Sdk.OgcFeatures.Styles.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaOgcFeatures(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var styles = provider.GetRequiredService<IHonuaOgcStylesClient>();

var list = await styles.ListStylesAsync(cancellationToken);
var styleId = list.Default ?? list.Styles[0].Id;

// MapLibre by default; request SLD via the encoding argument.
var sheet = await styles.GetStylesheetAsync(styleId, OgcStyleEncoding.MapboxStyle, cancellationToken);
var metadata = await styles.GetStyleMetadataAsync(styleId, cancellationToken);

await styles.UpdateStyleAsync(styleId, sheet.Content, strict: true, cancellationToken);
```

## Documentation

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Feature edits](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/feature-edits.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)
