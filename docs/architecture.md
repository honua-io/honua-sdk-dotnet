---
type: concept
title: "How the packages relate"
description: "A one-page map of the Honua.Sdk packages: which package owns which surface, what depends on what, and why the abstractions package sits underneath."
resource: "https://github.com/orgs/honua-io/packages?repo_name=honua-sdk-dotnet"
tags: [architecture, packages]
---
# Architecture overview

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for browser gRPC-Web setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

A one-page map of how the Honua .NET SDK packages relate. Use this when
you're choosing which package(s) to take a dependency on, or when you need
to reason about how data flows through the SDK.

## The layers

`Honua.Sdk` is a meta / umbrella package that fans out across the 15
sub-packages below. Installing it brings in every other `Honua.Sdk.*` package
and exposes a single `AddHonua(o => o.BaseAddress = ...)` DI extension. The
per-package `AddHonua*` extensions remain available unchanged.

```
                          your application code
                                   │
                                   ▼
┌─────────────────────────────────────────────────────────────────────┐
│  Honua.Sdk  (meta / umbrella; fans out across the 15 sub-packages)  │
└─────────────────────────────────────────────────────────────────────┘
                                   │
                                   ▼
┌─────────────────────────────────────────────────────────────────────┐
│                  Honua.Sdk.Abstractions                             │
│ Provider-neutral interfaces:                                        │
│   IHonuaFeatureQueryClient  IHonuaFeatureEditClient                 │
│   IHonuaFeatureAttachmentClient  IHonuaFeatureStreamClient          │
│ Shared types: SourceDescriptor, FeatureQueryRequest, Studio reports,│
│   Console shells/environments, plugin manifests, exceptions         │
│ Offline sync contracts: manifests, sync state, checkpoints,         │
│   conflicts, storage (under `Honua.Sdk.Offline.Abstractions.*`)     │
└─────────────────────────────────────────────────────────────────────┘
        ▲                  ▲                  ▲                  ▲
        │                  │                  │                  │
┌───────┴─────┐ ┌──────────┴─────────┐ ┌──────┴────┐ ┌───────────┴────┐
│   Grpc      │ │ OgcFeatures        │ │GeoServices│ │  Catalogs      │
│             │ │ (incl. WFS 2.0)    │ │           │ │ (STAC + Records)│
│ Native gRPC │ │ OGC API Features + │ │FeatureSrvr│ │ Catalog        │
│ FeatureSvc  │ │ WFS read/query     │ │ +Routing  │ │ search         │
│ +ProcessSvc │ │                    │ │           │ │                │
└─────────────┘ └────────────────────┘ └───────────┘ └────────────────┘
        ▲                                                       ▲
        │           (other clients use these for queries)       │
┌───────┴─────────────────────────────────────────────────────┴────┐
│  Honua.Sdk.Admin     (REST control-plane + Catalog + Geocoding)   │
│  Honua.Sdk.Processes (OGC API Processes REST + job models)        │
│  Honua.Sdk.Spec      (validate / plan / apply stream / artifacts) │
│  Honua.Sdk.Studio    (analysis report retrieve / render)          │
│  Honua.Sdk.ConsoleShare (share access / link / embed / export /   │
│                          traffic / open-data DCAT+STAC)           │
│  Honua.Sdk.Scenes    (scene metadata, render endpoints)           │
│  Honua.Sdk.Coverages (OGC API Coverages + WCS 2.0 raster client)  │
│  Honua.Sdk.Cog       (managed COG tiles + bounded Range session)  │
│  Honua.Sdk.AI        (M.E.AI AIFunction + MCP tools & safety)     │
└───────────────────────────────────────────────────────────────────┘

           ┌──────────────────────────────┬──────────────────────────┐
           │                              │                          │
           ▼                              ▼                          ▼
┌─────────────────────┐    ┌─────────────────────────┐  ┌────────────────────┐
│ Honua.Sdk.Geometry  │    │ Honua.Sdk.Offline       │  │ Honua.Sdk.Field    │
│ NTS / ProjNet:      │    │ Push/pull planner over  │  │ Form / validation  │
│ planar, CRS,        │    │ shared query/edit/stream│  │ / workflow         │
│ geofence, indices   │    │ (contracts live in      │  │ contracts          │
│                     │    │ Honua.Sdk.Abstractions) │  │                    │
└─────────────────────┘    └─────────────────────────┘  └────────────────────┘
```

## Picking the right package

| You want to … | Take a dependency on |
|---|---|
| Run typed gRPC queries / edits against a Honua server | `Honua.Sdk.Grpc` |
| Read OGC API Features / WFS / FeatureServer / STAC / OGC API Records | `Honua.Sdk.OgcFeatures` (includes WFS 2.0) / `Honua.Sdk.GeoServices` / `Honua.Sdk.Catalogs` (STAC + OGC API Records) |
| Manage services, layers, connections, styles, metadata, roles, users, alerts, observability, feature-event replay, and streaming subscriber operations | `Honua.Sdk.Admin` |
| Work with OGC API Processes jobs over browser-safe REST | `Honua.Sdk.Processes` |
| Use native ProcessService job lifecycle calls | `Honua.Sdk.Grpc` (`IHonuaProcessGrpcClient`) |
| Forward / reverse / autocomplete geocode | `Honua.Sdk.Admin` (`IHonuaGeocodingClient`) |
| Validate / plan / apply spec workspaces or retrieve cached spec artifacts | `Honua.Sdk.Spec` |
| Retrieve structured analysis reports or render them to Markdown/HTML | `Honua.Sdk.Studio` |
| Read Console Share detail, update access, manage public-link / embed-token lifecycle, drive scheduled exports and traffic, or publish open-data (DCAT / STAC) | `Honua.Sdk.ConsoleShare` |
| Discover or resolve scenes / offline scene packages | `Honua.Sdk.Scenes` |
| Read raster coverages over OGC API Coverages or WCS 2.0.1 | `Honua.Sdk.Coverages` |
| Stream Apache Arrow record batches from OGC Features or GeoServices | `Honua.Sdk.Arrow` (opt-in) |
| Read Cloud-Optimized GeoTIFF (COG) tiles or bounded HTTP Range windows | `Honua.Sdk.Cog` |
| Expose Honua tools to `Microsoft.Extensions.AI` or MCP hosts with safety guardrails | `Honua.Sdk.AI` |
| Perform CRS transforms, planar predicates, geofence evaluation | `Honua.Sdk.Geometry` |
| Build offline sync (push/pull, conflicts, manifests) | `Honua.Sdk.Offline` (offline contracts ship in `Honua.Sdk.Abstractions`) |
| Define / validate field forms, run record workflows | `Honua.Sdk.Field` |
| Write a library that's agnostic to transport | `Honua.Sdk.Abstractions` only |
| Model Console shells, route guards, environment profiles, and mTLS state | `Honua.Sdk.Abstractions` |
| Emit a sanitized support bundle or perform bounded read-only replay | Install the separate `Honua.Sdk.Cli` .NET tool and run `honua doctor` |

## How clients compose

### Protocol dependency boundary

`Honua.Sdk.Grpc` is the canonical home for gRPC geometry conversion:
`Honua.Sdk.Grpc.GrpcGeometryConverter`, `HonuaGrpcCoordinateEncoding`,
`HonuaGrpcGeometryReadOptions`, and `HonuaGrpcGeometryWriteOptions`.

For 5.x binary compatibility, `Honua.Sdk.Geometry` temporarily retains its
legacy copies of those types marked `[Obsolete]` alongside its transitive
`Geospatial.Grpc` package reference. Removing them inside a 5.x minor release
would fail binary API compatibility.

**6.0.0 removal plan:** In the `6.0.0` major release, remove the obsolete
`Honua.Sdk.Geometry.GrpcGeometryConverter`, `HonuaGrpcCoordinateEncoding`,
`HonuaGrpcGeometryReadOptions`, and `HonuaGrpcGeometryWriteOptions` types and
drop the `Geospatial.Grpc` package reference from `Honua.Sdk.Geometry` so the
base geometry package is completely protocol-neutral (see
[migration-2.0.md](migration-2.0.md#grpc-geometry-converter-boundary-600)).
Applications and SDK callers should use `Honua.Sdk.Grpc.GrpcGeometryConverter`
exclusively.

- Feature protocol clients also implement the shared
  `IHonuaFeatureQueryClient` / `IHonuaFeatureEditClient` /
  `IHonuaFeatureAttachmentClient`. The same `AddHonua*` extension that
  registers the native interface also registers the abstractions, so
  consumer code can ask for either.
- `HonuaSource` (in `Honua.Sdk.Abstractions`) wraps a `SourceDescriptor` plus
  a query / edit client and exposes a `Protocol<T>()` escape hatch to recover
  the native interface when you need protocol-specific calls.
- Exceptions all derive from `Honua.Sdk.Abstractions.HonuaException` —
  including configuration failures (`HonuaConfigurationException`) and each
  protocol-specific failure type. One `catch (HonuaException)` covers the SDK.

## Authentication and transport

All clients share the same `IHonuaAuthenticationOptions` surface
(`ApiKey` / `BearerToken` plus refreshable provider delegates and
`IHonuaAccessTokenProvider`). HTTPS is required for credential transport,
with a loopback exception for local development.

See [authentication.md](authentication.md) for the full storage / refresh /
failure story and [troubleshooting.md](troubleshooting.md) for common
failure modes.
