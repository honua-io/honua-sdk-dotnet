---
type: guide
title: "Upgrading to 7.0.0"
description: "Breaking changes in Honua .NET SDK 7.0.0 and exact code updates for consumers upgrading from 6.x."
resource: "https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/CHANGELOG.md"
tags: [migration, breaking-changes, upgrade]
---
# Upgrading to 7.0.0

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST notes below cover compatibility workflows.

Honua .NET SDK `7.0.0` ships all 19 packages in lockstep (`Honua.Sdk`, 17 library packages, and `Honua.Sdk.Cli`). Review each breaking change below before upgrading from `6.x`. For the prior major release, see [Upgrading to 6.0.0](migration-6.0.md).

## 1. Target framework: `net11.0` only

All packages now target `net11.0` only (`net10.0` multi-targeting was dropped). Upgrade your build toolchain to the pinned .NET 11 SDK (`global.json`) and update application target frameworks to `net11.0`.

## 2. Removed query property aliases

The obsolete query property aliases retained during the `6.x` line have been removed:

- `FeatureQueryBase.ObjectIds` — use `Ids` instead.
- Obsolete `QueryRelatedRecordsRequest` aliases — use the canonical property names on `QueryRelatedRecordsRequest`.

```csharp
using Honua.Sdk.Abstractions.Features;

var query = new FeatureQueryRequest
{
    Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 },
    Ids = [101, 102],
    Fields = ["name", "status"],
    IncludeGeometry = false,
};
```

## 3. Repository certification artifacts removed

Committed certification evidence and ledger files were removed from the repository. Consumers referencing NuGet packages are unaffected; automation should consume CI-generated artifacts instead of checked-in files.

## Entry points

Three entry points share the same `HonuaSdkOptions` configuration and expose the same clients through `IHonuaClient`:

- `services.AddHonuaClient(o => ...)` returns a composable `IHonuaBuilder` for ASP.NET Core / Generic Host apps.
- `IHonuaClient` provides access to every enabled protocol and admin client from DI or a standalone client.
- `HonuaClient.Create(new Uri(...), o => ...)` creates a disposable standalone `IHonuaClient` for console apps and tools without a DI host.
