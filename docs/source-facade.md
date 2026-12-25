---
type: reference
title: "Source facade"
description: "An additive, source-oriented abstraction over the protocol-native clients, for code that should not care which protocol answers."
resource: "https://github.com/orgs/honua-io/packages?repo_name=honua-sdk-dotnet"
tags: [source-facade, abstraction]
---
# Source Facade

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

`Honua.Sdk.Abstractions` includes an additive source-oriented facade over the
existing protocol clients. Native clients remain the implementation surface;
`IHonuaSource` gives application code one place to query, drain pages, ask for
feature IDs, apply supported edits, and reach the native client when a
protocol-specific method is needed.

## Core Types

- `SourceDescriptor` is the serializable source identity: `Id`, `Protocol`,
  `Locator`, declared `Capabilities`, optional `Schema`, and `Attribution`.
- `SourceLocator` carries protocol-specific addressing fields such as
  `ServiceId`, `LayerId`, `CollectionId`, and `TypeName`.
- `SourceQuery` is the source-oriented query request. `HonuaSource` maps it to
  the existing `FeatureQueryRequest` and fills `FeatureQueryRequest.Source`
  from the descriptor.
- `IHonuaSource` is the runtime handle with `QueryAsync()`,
  `QueryPagesAsync()`, `QueryAllAsync()`, `QueryObjectIdsAsync()`,
  `GetDescriptorAsync()`, `ApplyEditsAsync()`, and `Protocol<TClient>()`.

```csharp
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;

var source = new HonuaSource(
    new SourceDescriptor
    {
        Id = "parks",
        Protocol = FeatureProtocolIds.GeoServicesFeatureService,
        Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 }
    },
    queryClient,
    editClient,
    nativeClient);

var page = await source.QueryAsync(new SourceQuery
{
    Where = "status = 'open'",
    FilterLanguage = FeatureFilterLanguage.SqlWhere,
    Limit = 25,
});
```

`IHonuaSourceFactory.FromDescriptor()` opens a source on the server the client is
configured for. It throws `HonuaConfigurationException` when `Locator.Url` is an
absolute URL outside the protocol's address on that server, such as
`rest/services/` below the configured base address and its path. Configure a client
with the base address of the other server instead. gRPC has no address of its own,
so a gRPC source may be at any URL below the configured base address.

`SourceQuery` also carries the shared high-value query facets: output fields,
order by, offset/count, distinct, count-only, IDs-only, extent-only, bounding
boxes, explicit geometry spatial filters, output CRS, time filters, statistics,
group-by fields, and having
clauses. Adapters map only the facets their backing protocol supports. Unsupported
facets fail with `NotSupportedException` instead of being ignored.

Every result names its coordinates' reference system in `FeatureQueryResult.Crs`,
as the server stated it, for example `EPSG:3857`. A shared OGC API Features query puts
longitude or easting first, whatever order the server sent. The protocol's own item
methods return the rows as sent, and `Crs` is the server's URI when latitude or northing
comes first. GeoJSON that names no system is `EPSG:4326`, as its standard requires. `Crs`
is null when the server did not say. The SDK never converts geometry to another system
and never repeats the requested system as if it were the answer, so compare `Crs` with
`OutputCrs` when the difference matters.

The OData client is not a source, but `ODataEntityPage.Crs` states the same. OData
cannot convert geometry, so a read with `ODataQueryOptions.OutputCrs` throws
`HonuaODataException` when the server returns another system.

A long `Ids` or `FeatureIds` list needs no special handling. GeoServices REST sends
a long filter in the request body, where the server accepts up to 10,000 IDs. The gRPC, OGC API Features and WFS clients read
a long list in several requests and return the rows as one result, with
`NumberMatched` left null. Such a list cannot be combined with `OrderBy` or
`ReturnDistinct`, which need one answer. OGC API Features and WFS have no
request body for any other long filter: the server refuses it with HTTP 414, and the
exception says so. The OData client sends a read with a long filter in the body of a
`$batch` request, and does not retry when only the answer inside the batch asks for it. Put a long id list in `ODataQueryOptions.ObjectIds`: the server limits
how many values one filter may list, and `QueryPagesAsync` and `GetCountAsync` read such
a list in several requests.

`GetDescriptorAsync()` asks a backing provider for source schema and capability
metadata when the client implements descriptor discovery. GeoServices maps layer
metadata directly; OGC API Features combines collection metadata with
`queryables`; WFS combines `GetCapabilities` with `DescribeFeatureType`; gRPC
reads the layer description, or feature query metadata plus an extent-only query
from a server that has no layer description.

## Protocol IDs

Use `FeatureProtocolIds` for stable protocol identifiers. The facade accepts
existing provider-name aliases and normalizes them to canonical IDs:

| Canonical ID | Common aliases |
| --- | --- |
| `grpc` | `grpc` |
| `geoservices-feature-service` | `geoservices-featureserver`, `featureserver`, `FeatureServer` |
| `geoservices-map-service` | `map-server`, `mapserver` |
| `geoservices-image-service` | `image-server`, `imageserver` |
| `geoservices-geometry-service` | `geometry-server`, `geometryserver` |
| `geoservices-gp-service` | `gp-server`, `gpserver` |
| `ogc-features` | `ogc-api-features`, `ogcapi-features`, `ogc_features`, `OgcFeatures` |
| `ogc-tiles` | `ogc-tiles` |
| `ogc-maps` | `ogc-maps` |
| `stac` | `stac` |
| `wfs` | `wfs`, `wfs-2.0` |
| `wms` | `wms`, `wms-1.3.0` |
| `wmts` | `wmts`, `wmts-1.0.0` |
| `odata` | `odata`, `odata-v4` |
| `maplibre-vector` | `maplibre-vector` |
| `maplibre-raster` | `maplibre-raster` |
| `maplibre-geojson` | `maplibre-geojson` |

Call `FeatureProtocolIds.Normalize()` or `FeatureProtocolIds.Matches()` when
persisted descriptors may contain older provider names.

## Capabilities

Use `FeatureCapabilities` for shared capability identifiers. The .NET facade
advertises the cross-SDK capability vocabulary: query, aggregate query, spatial
aggregate, extent, query-object-IDs, related records, edits, attachments, render,
tiles, SQL, stream/page iteration, PBF, connect, image, geometry, geoprocess, and
processes. Query facets such as `SourceQuery.TimeFilter` and spatial
relationships remain modeled on the query request instead of being exported as
shared capability IDs. `FeatureProtocolCapabilities` contains protocol defaults
and helpers for union/intersection when a caller is building a multi-source view.

`HonuaSource` intersects declared descriptor capabilities with runtime client
capabilities. A discovered descriptor lists edits, attachments and related records
only when the server declares them: for the layer in GeoServices and gRPC, and for
the whole service in OGC API Features (the create-replace-delete conformance class)
and WFS (the `Transaction` operation). When a gRPC server has no layer description,
the descriptor lists reads only.

## Native Escape Hatch

The facade does not replace protocol-native clients. Use `Protocol<TClient>()`
for operations outside the shared source surface:

```csharp
var featureServer = source.Protocol<IHonuaFeatureServerClient>(
    FeatureProtocolIds.GeoServicesFeatureServer);

var layerInfo = await featureServer!.GetLayerInfoAsync("parks", 0);
```
