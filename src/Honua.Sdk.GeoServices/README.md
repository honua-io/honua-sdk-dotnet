# Honua.Sdk.GeoServices

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

REST clients for the Honua FeatureServer (GeoServices REST GeoServices-compatible) read,
query, statistics, and apply-edits API, plus the GeoServices NAServer routing,
service-area, and closest-facility client.

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.GeoServices/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.GeoServices
```

## Quick usage

```csharp
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaFeatureServer(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var client = provider.GetRequiredService<IHonuaFeatureServerClient>();

await foreach (var page in client.QueryPagesAsync(
    "parcels",
    layerId: 0,
    new FeatureServerQueryParams
    {
        Where = "state = 'CO'",
        OutFields = "objectid,parcel_no,acres",
        ResultRecordCount = 1000,
        OutSR = 4326,
    },
    cancellationToken))
{
    Console.WriteLine($"Page with {page.Features?.Count ?? 0} features");
}
```

### GeoServices REST sources (import)

`HonuaFeatureServerClient` can also read an external GeoServices REST service. Parse the
service root URL: it may carry a path prefix (hosted GIS organization `/<org>/gis/`, a web
adaptor's `/gis/`), folders (`Utilities/Water`), and `FeatureServer` or
`MapServer`. Discovery, query, `queryAttachments` and attachment requests all
resolve under that root.

```csharp
using Honua.Sdk.GeoServices.FeatureServer;

var root = GeoServicesServiceRoot.Parse(
    new Uri("https://gis.example.com/gis/rest/services/Utilities/Water/MapServer"));
var source = new HonuaFeatureServerClient(httpClient, root.ToClientOptions());

var layer = await source.GetLayerInfoAsync(root.ServiceId, 0, cancellationToken);
var attachments = await source.QueryAttachmentsAsync(root.ServiceId, 0, [1, 2, 3], cancellationToken);
```

The client reads JSON, error and vector feature bodies up to
`HonuaFeatureServerClientOptions.MaxResponseBytes`. For a client registered with
`AddHonuaFeatureServer`, set `FeatureServerMaxResponseBytes`. The default is 64 MiB, the
same limit honua-server's importer uses. A larger body throws
`HonuaFeatureServerResponseTooLargeException`. When `Content-Length` declares a
larger body, the client throws before reading any of it. Otherwise it stops
reading at the limit.

For source inventories that must distinguish an omitted member from an explicit
`false` or `null`, the concrete client also exposes `GetServiceMetadataAsync` and
`GetLayerMetadataAsync`. These return unprojected `JsonDocument` instances through
the same bounded, error-aware transport. The caller owns and must dispose each
document; the HTTP response is disposed before the method returns. Typed metadata
methods remain available for ordinary reads.

```csharp
using var metadata = await source.GetLayerMetadataAsync(root.ServiceId, 0, cancellationToken);
var advertisedAttachments = metadata.RootElement.TryGetProperty("hasAttachments", out var value)
    ? value.Clone()
    : (System.Text.Json.JsonElement?)null;
```

Count-only queries require an explicit numeric `count` in the source response.
`QueryCountAsync` throws `HonuaFeatureServerException` when the count is omitted or null,
so an unavailable count is never reported as an empty source. An explicit zero remains zero.

### Routing

```csharp
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.GeoServices.Routing;

services.AddHonuaRouting(o => o.BaseAddress = new Uri("https://your-honua-server"));

var router = provider.GetRequiredService<IHonuaRoutingClient>();
var route = await router.GetDirectionsAsync(
    new RouteDirectionsRequest
    {
        Origin = RoutingLocation.FromLatitudeLongitude(40.0150, -105.2705, "Boulder"),
        Destination = RoutingLocation.FromLatitudeLongitude(39.7392, -104.9903, "Denver"),
    },
    cancellationToken);
```

### Raster (ImageServer)

`AddHonuaImageServer` registers the read-only ImageServer client plus the
provider-neutral `IHonuaRasterDataClient` (raster metadata, coverage statistics,
and a windowed/subset read). A raster geoprocessing tool can resolve
`IHonuaRasterDataClient` from DI and read a clipped window of a large raster
rather than transferring the whole dataset:

```csharp
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.Extensions;

services.AddHonuaImageServer(o => o.BaseAddress = new Uri("https://your-honua-server"));

var raster = provider.GetRequiredService<IHonuaRasterDataClient>();

var metadata = await raster.GetRasterMetadataAsync(
    new RasterMetadataRequest { Source = new SpatialDataSource { ServiceId = "Elevation" } },
    cancellationToken);

// Read a clipped window (bbox extent sampled to a target pixel size) as GeoTIFF.
await using var window = await raster.ReadWindowAsync(
    new RasterWindowReadRequest
    {
        Source = new SpatialDataSource { ServiceId = "Elevation" },
        Extent = new FeatureBoundingBox { MinX = -158, MinY = 21, MaxX = -157, MaxY = 22, Crs = "4326" },
        Width = 512,
        Height = 512,
        Format = RasterWindowFormat.GeoTiff,
    },
    cancellationToken);

await using var file = File.Create("window.tif");
await window.Content.CopyToAsync(file, cancellationToken);
```

`BandIndexes` and `BandIndex` count from 1, as in every other raster provider of the SDK; the client converts
them to the zero-based `bandIds` of the service.

The umbrella `Honua.Sdk` package exposes this via the `UseImageServer` flag on
`AddHonua(...)`.

#### Raster output (write) stance

`IHonuaRasterDataClient` is **read-only** by design: it covers raster metadata,
coverage statistics, and windowed reads. The Honua server does expose a raster
*write* path — the admin multipart raster import endpoint
(`POST /api/v1/admin/import/raster`, GeoTIFF / world-file upload into PostGIS) —
but it lives on the privileged Admin surface and is not part of the raster-data
read contract. A geoprocessing tool that produces a raster should write a GeoTIFF
locally (for example from a `ReadWindowAsync` window or a computed result) and
register it through that admin raster import endpoint.

The write half is exposed by `Honua.Sdk.Admin` via `IHonuaAdminRasterImportClient`
(included in `IHonuaAdminClient`), completing the raster geoprocessing round-trip:

```csharp
using Honua.Sdk.Admin.Models;

// Read half  (Honua.Sdk.GeoServices): IHonuaRasterDataClient.ReadWindowAsync(...)
// Write half (Honua.Sdk.Admin):
await using var tiff = File.OpenRead("output.tif");
var result = await adminClient.ImportRasterAsync(new RasterImportRequest
{
    Content = tiff,
    FileName = "output.tif",
    LayerId = 7,
    Name = "GP result",
    Srid = 4326,
});

var formats = await adminClient.GetSupportedRasterFormatsAsync();
```

## Documentation

### Portal facade repoint (`Honua.Sdk.GeoServices.Portal`)

`IHonuaPortalClient` / `HonuaPortalClient` connects to a Honua `/sharing/rest` Portal facade so
migrated workflows can authenticate with `generateToken`, inspect `/sharing/rest/info` and
`/sharing/rest/portals/self`, page through `/sharing/rest/search`, look up entries under
`/sharing/rest/content/items/{id}`, and open resolved FeatureServer URLs with the Portal token
propagated automatically as `Authorization: Bearer`.

`BaseAddress` accepts either a Honua root URL (`https://your-honua-server`, with an optional path
prefix) or a `/sharing/rest` URL and normalizes it via `PortalAddress`.

```csharp
using Honua.Sdk.GeoServices.Extensions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaPortal(o => o.BaseAddress = new Uri("https://your-honua-server"));
var provider = services.BuildServiceProvider();

var portal = provider.GetRequiredService<IHonuaPortalClient>();
var credential = await portal.GenerateTokenAsync(
    new PortalGenerateTokenRequest { Username = "analyst", Password = "secret" },
    cancellationToken);
// credential.Expires preserves the server contract in Unix milliseconds; credential.ExpiresAt converts to UTC.

await foreach (var page in portal.SearchPagesAsync(new PortalSearchRequest { Num = 25 }, cancellationToken))
{
    foreach (var entry in page.Results.Where(r => r.Type == "Feature Service"))
    {
        using var handle = portal.OpenFeatureService(entry);
        var info = await handle.FeatureServerClient.GetServiceInfoAsync(handle.ServiceId, cancellationToken);
        var layerId = handle.LayerId ?? info.Layers![0].Id;
        var features = await handle.FeatureServerClient.QueryAsync(
            handle.ServiceId,
            layerId,
            new FeatureServerQueryParams { Where = "1=1" },
            cancellationToken);
    }
}
```

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Feature edits](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/feature-edits.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)
