# Honua.Sdk.Cog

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

## Budget and promotion errors

- HTTP `501 Not Implemented` throws `HonuaCogUnsupportedCapabilityException` with `Disposition` and `Promotion` (`ProcessId = "raster.resample"`).
- HTTP `413 Payload Too Large` and `429 Too Many Requests` throw `HonuaCogBudgetException` (deriving from `HonuaRasterBudgetException`) with typed budget diagnostics, `FailureReceipt`, and asynchronous promotion hints.

## Optional server capability requirement

- Managed tile serving (`IHonuaCogClient.GetTileAsync` against `GET api/v1/cloud-rasters/{id}/tiles/{tms}/{z}/{x}/{y}.{format}`) is an optional Pro-edition feature that requires the Honua Server capability `raster.cloud-cog-serving`. Because this package is opt-in and negotiated at runtime, it does not raise the base repository server capability floor in `release/sdk-capability-baseline.json`.
- Direct HTTP Range sessions (`HonuaCogSession.Open(Uri)`) read any Range-capable COG endpoint directly without requiring Honua Server.
