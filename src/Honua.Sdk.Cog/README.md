# Honua.Sdk.Cog

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

Cloud-Optimized GeoTIFF (COG) managed tile client and bounded HTTP Range session for Honua Server.

## Installation

```bash
dotnet add package Honua.Sdk.Cog
```

## Quick start

```csharp
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaCog(options =>
{
    options.BaseAddress = new Uri("https://honua.example.com");
    options.ApiKey = apiKey;
});

using var provider = services.BuildServiceProvider();
var cog = provider.GetRequiredService<IHonuaCogClient>();

// Managed Honua COG tile route
var tile = await cog.GetTileAsync(
    cloudRasterId: 42,
    new CogTileRequest { Z = 10, X = 164, Y = 395, OutputFormat = "png" });

// Bounded direct HTTP Range session
using var session = cog.OpenSession(new Uri("https://assets.example.com/dem-cog.tif"));
var metadata = await session.InspectAsync();
var evaluation = cog.CheckSupport(metadata, CogTileOutputFormat.Png);
```

## Read a window

`HonuaCogSession.ReadWindowAsync` returns decoded samples in band, row, column order. `ValidityMask` has one
byte per sample: 1 for a measured value, 0 for a pixel that is outside the raster, missing from the file, masked
or equal to the NoData value. Invalid samples hold the NoData value, or zero when there is none.

`IHonuaRasterDataClient.ReadWindowAsync` honours these request fields and throws `NotSupportedException` for a
value it cannot honour:

| Field | Behaviour |
|---|---|
| `BandIndexes` | Bands counted from 1, returned in the requested order. |
| `ResamplingMethod` | `Nearest` (the default) and `Bilinear`. |
| `NoData` | One number that fits the pixel type. Matching pixels become invalid, and every invalid pixel holds it. |
| `Extent.Crs` | Converted to the CRS of the raster. EPSG:4326, 4258, 4269, 3857 and the UTM zones on WGS 84, ETRS89 and NAD83 are supported on both sides; ETRS89 and NAD83 are treated as equal to WGS 84. Without a CRS, the extent is in the CRS of the raster. |
| `OutputSpatialReference` | Must equal the CRS of the extent. |
| `Selector`, `AdditionalParameters`, other formats | Not supported. |

`CogMetadata.Srid` is null and `HasCustomCrs` is true when a file defines its own CRS instead of naming an EPSG code.

## Budget and promotion errors

- HTTP `501 Not Implemented` throws `HonuaCogUnsupportedCapabilityException` with `Disposition` and `Promotion` (`ProcessId = "raster.resample"`).
- HTTP `413 Payload Too Large` and `429 Too Many Requests` throw `HonuaCogBudgetException` (deriving from `HonuaRasterBudgetException`) with typed budget diagnostics, `FailureReceipt`, and asynchronous promotion hints.

## Optional server capability requirement

- Managed tile serving (`IHonuaCogClient.GetTileAsync` against `GET api/v1/cloud-rasters/{id}/tiles/{tms}/{z}/{x}/{y}.{format}`) is an optional Pro-edition feature that requires the Honua Server capability `raster.cloud-cog-serving`. Because this package is opt-in and negotiated at runtime, it does not raise the base repository server capability floor in `release/sdk-capability-baseline.json`.
- Direct HTTP Range sessions (`HonuaCogSession.Open(Uri)`) read any Range-capable COG endpoint directly without requiring Honua Server.
