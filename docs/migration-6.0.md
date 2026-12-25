---
type: guide
title: "Upgrading to 6.0.0"
description: "Breaking changes in Honua .NET SDK 6.0.0 and exact code updates for consumers upgrading from 5.x."
resource: "https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/CHANGELOG.md"
tags: [migration, breaking-changes, upgrade]
---
# Upgrading to 6.0.0

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST notes below cover compatibility workflows.

Honua .NET SDK `6.0.0` completes the breaking API cleanup planned for the 6.0 major line. Review each change below before upgrading from `5.x`.

## 1. Safe and native defaults

### Atomic edit rollback (`RollbackOnFailure = true`)

Batch edit requests now roll back the entire batch by default if any single edit fails:

- `Honua.Sdk.Abstractions.Features.ApplyEditsRequest.RollbackOnFailure` now defaults to `true` (previously `false`).
- `Honua.Sdk.Grpc.Models.ApplyEditsRequest.RollbackOnFailure` now defaults to `true` (previously `false`).
- `Honua.Sdk.Grpc.Models.ApplyServiceEditsRequest.RollbackOnFailure` now defaults to `true` (previously `false`).

If your workflow depends on partial-commit semantics, set `RollbackOnFailure = false` explicitly on the request. `OfflineSyncEngine` continues to set `RollbackOnFailure = false` explicitly.

### Opt-in WFS 2.0 registration (`HonuaSdkOptions.UseWfs = false`)

`HonuaSdkOptions.UseWfs` now defaults to `false` (previously `true`), matching other opt-in compatibility protocols. Applications that inject `IHonuaWfsClient` via `AddHonua(...)` must opt in explicitly:

```csharp
using Honua.Sdk;

builder.Services.AddHonua(options =>
{
    options.BaseAddress = new Uri("https://maps.example.com");
    options.UseWfs = true;
});
```

## 2. Canonical query vocabulary

Honua-native query request models now use Honua's canonical query property names across `Honua.Sdk.Abstractions` and `Honua.Sdk.Grpc`.

### `SourceQuery` and `FeatureQueryRequest` (`Honua.Sdk.Abstractions.Features`)

Both types now inherit `FeatureQueryBase` and rename:

| 5.x property | 6.0.0 property |
| --- | --- |
| `OutFields` | `Fields` |
| `ReturnGeometry` | `IncludeGeometry` |

### `QueryFeaturesRequest` (`Honua.Sdk.Abstractions.Features` and `Honua.Sdk.Grpc.Models`)

| 5.x property | 6.0.0 property | Applies to |
| --- | --- | --- |
| `OutFields` | `Fields` | Abstractions and gRPC |
| `ObjectIds` | `Ids` | Abstractions and gRPC |
| `ReturnGeometry` | `IncludeGeometry` | Abstractions and gRPC |
| `ResultOffset` | `Offset` | Abstractions and gRPC |
| `ResultRecordCount` | `Limit` | Abstractions and gRPC |
| `OutSr` | `OutputCrs` | gRPC |

GeoServices REST compatibility models in `Honua.Sdk.GeoServices` keep their wire-contract property names unchanged.

## 3. Protobuf-free `Honua.Sdk.Geometry`

`Honua.Sdk.Geometry` no longer depends on `Geospatial.Grpc` or `Google.Protobuf`. The `[Obsolete]` protobuf conversion types have been removed from `Honua.Sdk.Geometry`:

- `Honua.Sdk.Geometry.GrpcGeometryConverter`
- `Honua.Sdk.Geometry.GrpcGeometryOptions`
- `Honua.Sdk.Geometry.HonuaGrpcCoordinateEncoding`
- `Honua.Sdk.Geometry.HonuaGrpcGeometryReadOptions`
- `Honua.Sdk.Geometry.HonuaGrpcGeometryWriteOptions`
- `Honua.Sdk.Geometry.CoordinateSequenceCodec`

Update any gRPC geometry conversion call sites to reference `Honua.Sdk.Grpc` and use `Honua.Sdk.Grpc.GrpcGeometryConverter` (along with `Honua.Sdk.Grpc.HonuaGrpcCoordinateEncoding`, `Honua.Sdk.Grpc.HonuaGrpcGeometryReadOptions`, and `Honua.Sdk.Grpc.HonuaGrpcGeometryWriteOptions`).

## 4. Consolidated `HonuaAuthenticatedClientOptionsBase`

`Honua.Sdk.Abstractions` introduces `public abstract class HonuaAuthenticatedClientOptionsBase : HonuaClientOptionsBase, IHonuaAuthenticationOptions`, and all concrete authenticated client options classes now inherit it instead of redeclaring authentication properties individually.

- Source compatibility for setting `ApiKey`, `ApiKeyProvider`, `BearerToken`, `BearerTokenProvider`, and `CredentialProvider` is preserved.
- Recompile any consumer binaries compiled against `5.x` assemblies because the declaring type of those authentication properties moved up to `HonuaAuthenticatedClientOptionsBase`.
