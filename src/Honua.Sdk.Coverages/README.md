# Honua.Sdk.Coverages

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

OGC API - Coverages and OGC WCS 2.0.1 client library for [Honua Server](https://github.com/honua-io/honua-server).

## Features

- **OGC API Coverages (`IHonuaOgcCoveragesClient` / `HonuaOgcCoveragesClient`)**:
  - Landing page (`GET /ogc/coverages`) and conformance (`GET /ogc/coverages/conformance`)
  - Coverage collections list and metadata (`GET /ogc/coverages/collections`, `/collections/{collectionId}`)
  - Field-selection JSON Schema (`GET /ogc/coverages/collections/{collectionId}/schema`)
  - Streaming coverage retrieval (`GET /ogc/coverages/collections/{collectionId}/coverage`) with `f`, `bbox`, `bbox-crs`, `crs`, `properties`, `resolution`, `scale-factor`, `scale-size`, `scale-axes`, `datetime`, repeated `subset`, and `token` query parameters plus `Content-Bbox`, `Content-Crs`, and `Link` response headers
- **OGC WCS 2.0.1 (`IHonuaWcsClient` / `HonuaWcsClient`)**:
  - `GetCapabilities`, `DescribeCoverage`, and streaming `GetCoverage` over Honua's `/ogc/wcs/{serviceId}`, `/ogc/services/{serviceId}/wcs`, and `/rest/services/{serviceId}/ImageServer/WCS` endpoints
  - OWS 2.0 `ExceptionReport` parsing into `HonuaOwsException`
- **Provider-neutral raster contract**: both clients implement `IHonuaRasterDataClient` (`GetRasterMetadataAsync` and `ReadWindowAsync`), using 1-based band indexes (`1..N`) matching OGC `x-ogc-propertySeq` and WCS `band1..bandN`
- **Budget enforcement**: HTTP 413 responses throw `HonuaRasterBudgetException` (deriving from `HonuaException`)
- **AOT & trim-compatible**: source-generated JSON serialization (`IsAotCompatible=true`, `IsTrimmable=true`)

## Server capabilities

`Honua.Sdk.Coverages` is opt-in (`HonuaSdkOptions.UseCoverages` and `HonuaSdkOptions.UseWcs` both default to `false`), so it does not expand the default SDK server-capability baseline. When enabled, the target Honua Server must advertise:

- `serve.ogc-api-coverages` for `IHonuaOgcCoveragesClient`
- `serve.wcs` for `IHonuaWcsClient`

## Install

```bash
dotnet add package Honua.Sdk.Coverages
```

## Quick usage

```csharp
using Honua.Sdk.Coverages;
using Honua.Sdk.Coverages.Extensions;
using Honua.Sdk.Coverages.Models;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Coverages.Wcs.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaCoverages(options =>
{
    options.BaseAddress = new Uri("https://honua.example.com");
    options.ApiKey = apiKey;
});
services.AddHonuaWcs(options =>
{
    options.BaseAddress = new Uri("https://honua.example.com");
    options.DefaultServiceId = "elevation";
    options.ApiKey = apiKey;
});

using var provider = services.BuildServiceProvider();

var coverages = provider.GetRequiredService<IHonuaOgcCoveragesClient>();
await using var geotiff = await coverages.GetCoverageAsync("1", new OgcCoverageRequest
{
    Format = OgcCoverageFormat.GeoTiff,
    Bbox = [-122.5, 37.7, -122.3, 37.8],
    ScaleWidth = 512,
    ScaleHeight = 512,
});

var wcs = provider.GetRequiredService<IHonuaWcsClient>();
var capabilities = await wcs.GetCapabilitiesAsync();
```
