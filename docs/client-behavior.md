---
type: reference
title: "Cross-cutting client behaviour"
description: "What applies to every client regardless of protocol: timeouts, retries, cancellation, header propagation and error mapping."
resource: "https://github.com/orgs/honua-io/packages?repo_name=honua-sdk-dotnet"
tags: [transport, retries, timeouts, errors]
---
# Client Behavior

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

This page documents the cross-cutting behavior that applies to the Honua SDK
clients: timeouts, retries, errors, pagination, and current endpoint coverage.
Runtime support is tracked separately in
[Browser And WebAssembly Support](browser-wasm-support.md).

## Timeouts and cancellation

Every DI-registered client exposes a `Timeout` option. The default is 100
seconds, matching the .NET `HttpClient` default. The value must be greater than
10 milliseconds and less than 24 hours.

```csharp
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.OgcFeatures.Wfs.Extensions;

builder.Services.AddHonuaGrpc(options =>
{
    options.BaseAddress = new Uri("http://localhost:18081"); // gRPC is h2c on 18081; an HTTPS URL uses gRPC-Web
    options.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddHonuaWfs(options =>
{
    options.BaseAddress = new Uri("http://localhost:18080");
    options.Timeout = TimeSpan.FromSeconds(30);
});
```

`Timeout` limits how long a client waits for the server to answer, including
retries, the sign-in and a resend after a refreshed sign-in. With retry enabled, one
attempt of a request that can be repeated may take about 45% of `Timeout`, so that a
second attempt still fits. A write that is never repeated may take the whole `Timeout`.
When the server asks for a longer pause than the time that is left, the client reports
that answer at once, with its `RetryAfter`. When a token
provider is set, the wait for the answer also covers the first bytes of a
JSON body that is short or does not state its length. Once the answer has started, `Timeout` limits
silence instead: a response body can take as long as it needs while data keeps
arriving, and fails when no data arrives for `Timeout`.

For a gRPC call with one answer, `Timeout` is the deadline of the call. For a
gRPC stream it limits the wait for each message.

Set `TotalTimeout` to also limit the whole call, including retries and reading
the complete response. It is not set by default,
and it can be at most 49 days.

```csharp
options.Timeout = TimeSpan.FromSeconds(30);      // fail after 30 seconds of silence
options.TotalTimeout = TimeSpan.FromMinutes(10); // and after 10 minutes in any case
```

A client that reads a whole answer into memory limits its size. It fails with the
`InvalidResponse` kind and the code `response_too_large`, in most clients at 64 MiB. Raise the limit of a download with
`MaxArtifactBytes` and `MaxEventLength` (Spec), `MaxRawResultBytes` (Processes), or
`MaxTileBytes` (OGC API Tiles, COG), and of a page of features with `MaxResponseBytes`
(OGC API Features, WFS) or `FeatureServerMaxResponseBytes` (FeatureServer). A file that you read yourself with
`GeoParquetVectorPayloadReader` has the limit `VectorPayloadReadOptions.MaxPayloadBytes`. Whatever you set, a client
holds at most 2 GiB of a file and 1 GiB of text such as GeoJSON. Calls that return a stream have no size limit,
because your code decides how much to read; only an Admin layer export stops, at its
download limit.

A spec apply stream that ends before its final event throws, because the apply
may still be running on the server.

A client that runs out of time throws `HonuaHttpException` or
`HonuaGrpcException` with `FailureKind == HonuaFailureKind.Timeout`, and the
message names the setting. The SDK sets `HttpClient.Timeout` to infinite on the
clients it registers. A client that you build on your own `HttpClient` follows
that client's `HttpClient.Timeout`.

Every asynchronous method accepts a `CancellationToken`. Canceling it always
throws `OperationCanceledException`, never a Honua exception.

## Retries

Retries are enabled by default and can be configured via `RetryCount` (range `0` to `4`, default `2` retries = 3 total sends; setting `0` disables retries) or via the legacy `EnableRetry` + `MaxRetryAttempts` pair. `MaxRetryAttempts` counts total sends including the original call (range `2` to `5`); setting a value outside that range throws `ArgumentOutOfRangeException`.

| Client family | Retried failures |
|---------------|------------------|
| gRPC | FeatureService `QueryFeatures` / `QueryFeaturesStream` and ProcessService `ValidatePlan`, `DryRunPlan`, `GetJob`, and `GetJobResult` retry on `Unavailable`, `Internal`, `Unknown`. `ApplyEdits` and `ApplyServiceEdits` with an idempotency key retry on `Unavailable` and lost connections |
| Admin, Geocoding, Spec, Processes, WFS, OGC API Features, OGC Records, STAC, Scenes | Safe HTTP methods (`GET`, `HEAD`, `OPTIONS`, `TRACE`) retry on `408`, `429`, all `5xx` responses, transport failures, and timeouts |
| GeoServices | Transient failures retry for `GET`, `HEAD`, `OPTIONS`, `TRACE`, `PUT`, `DELETE`, the idempotent `POST` `/query` fallback, and `applyEdits` with an idempotency key |

Write operations such as Admin mutations, FeatureServer `applyEdits` and gRPC edits without an idempotency key, and OGC
API Features create/update/delete calls are not retried by the default policy.
GeoServices `PUT`/`DELETE` requests are the exception because that client’s
shipped policy treats them as retryable. `MaxRetryAttempts` counts total sends,
including the original call.
Retrying writes should be an explicit application decision because a server may
apply a mutation before returning a transient failure.

A failure that asks for a wait of more than 49 days is reported at once, without a retry.

Authentication failures, validation errors, unsupported operations, parser
failures, and application-level protocol errors are not retried by the SDK.

## Error handling

Every failed REST request throws `HonuaHttpException` from
`Honua.Sdk.Abstractions`, whichever client sent it:

```csharp
using Honua.Sdk.Abstractions;
using Microsoft.Extensions.Logging;

try
{
    var layer = await client.GetLayerInfoAsync("parcels", 0, cancellationToken);
}
catch (HonuaHttpException failure) when (failure.FailureKind == HonuaFailureKind.Timeout)
{
    logger.LogWarning("{Message}", failure.Message);
}
```

| Member | Meaning |
|--------|---------|
| `StatusCode`, `HttpStatus` | Status of the HTTP response, or null when no response reported the failure. The SDK never fills in a status itself. |
| `ResponseBody`, `ProblemDetails` | What the server sent, and its problem document when it sent one. |
| `FailureKind` | Why it failed. Besides the kinds that follow the status, `Timeout`, `Transport`, `InvalidResponse` and `Configuration` cover failures that have no status. |
| `FailureReceipt.WriteMayHaveCommitted` | True when a write failed without an answer that settles it. Check the server before sending it again. |

`Message` carries the server's own explanation, including the first detail line of
a GeoServices error, for example `Unable to complete operation: 'OWNR' is not a
field`. When the server sent none, it names the server and the status. A gRPC
message always names the server.

A successful response that cannot be read, such as malformed JSON, fails with the
`InvalidResponse` kind.

These types derive from `HonuaHttpException` and exist only for the data they add:

| Package | Exception | Adds |
|---------|-----------|------|
| `Honua.Sdk.Abstractions` | `HonuaOwsException` | Exception code and locator from an OGC exception report (WFS, WMS, WMTS, WCS). |
| `Honua.Sdk.Admin` | `HonuaAdminApiException`, `HonuaAdminOperationException` | Capacity accounting; the name of the operation. |
| `Honua.Sdk.Processes` | `HonuaProcessesException` | The process job. |
| `Honua.Sdk.Spec` | `HonuaSpecException` | The structured spec problem. |
| `Honua.Sdk.GeoServices` | `HonuaFeatureServerException`, `HonuaPortalException` | Code and details of a GeoServices error envelope, which may arrive with status 200. |

gRPC clients throw `HonuaGrpcException`, which carries the gRPC status. `Internal`
and `Unknown` mean the same as HTTP `500`: `FailureKind` is `Server` and
`Retryable` is true. A gRPC call that is answered with a plain HTTP error has the
kind and code of that HTTP failure, and a read is retried only if `Retryable` is true. Both exceptions derive from `HonuaException`, so one `catch (HonuaException)` covers the SDK.

`ArgumentNullException`, `ArgumentException`, `InvalidOperationException`, and
`NotSupportedException` are used for local input/configuration problems before
or instead of a remote request.

## Migration source scans

`Honua.Sdk.Admin` exposes the migration scanner through
`HonuaAdminClient.ScanMigrationSourceAsync()`. The method posts
`MigrationInventoryScanRequest` to `/api/v1/admin/import/scan` and returns the
raw `MigrationSourceInventoryArtifact`; this endpoint does not use the usual
Admin `success/data` envelope.

Pass `exportJson: true` to request `/api/v1/admin/import/scan?export=json`.
The server still returns the same source inventory artifact shape, but may send
it as an indented JSON attachment for migration project repositories.

Treat the returned artifact as a planning document. `200 OK` only means the
server produced an artifact; callers must inspect
`scanCompleteness.status` and `overallCompatibility.level`. A successful HTTP
response can still carry `scanCompleteness.status = "failed"` when discovery
could not complete cleanly.

## Pagination

On `SourceQuery` and `FeatureQueryRequest`, for every protocol:

- `Limit` is the total number of features or object IDs across all pages. A limit
  of zero avoids the request. A trimmed page keeps its metadata and reports
  `HasMoreResults`.
- `PageSize` is the number of rows to request in one page.
- `MaxPages` stops after that many pages. Without it, paging continues to the last row, within the limits stated below the table.
  When more rows remain, the last page reports `HasMoreResults`. A GeoServices REST page reports it only when the
  server sets `exceededTransferLimit`.

An empty `Ids` or `FeatureIds` list selects no rows, unless the other list has
IDs. Leave both null to read every row. The same holds for the native ID lists of the FeatureServer, gRPC and OGC API
Features clients. Raw, stream and vector item requests of the OGC API Features
client throw `ArgumentException` for an empty list, because there is no payload to
return. In the OGC API Records and STAC clients an empty `Ids` or `ExternalIds`
list selects nothing, whatever the other list has: the typed methods return an
empty page, and the JSON and raw methods throw. A process whose layer selection has an empty `ObjectIds` list runs on no rows,
except zonal statistics, which needs a zone and throws `ArgumentException`.
Inline GeoJSON and artifact layers take no other selection and no field list: a built-in process throws
`ArgumentException` for one, because the server would run on every row.

`GetItemsPagesAsync`, `GetFeaturePagesAsync` and the native `QueryPagesAsync`
also accept `MaxPages`. Their `Limit`, `Count` and `ResultRecordCount` parameters
are page sizes, as the protocols define them.

`ListCollectionsAsync` of OGC API Features, OGC API Records and STAC reads every page of collections.

OGC API Features, WFS and GeoServices REST paging either returns every row or
throws. It throws `HonuaHttpException` with `FailureKind` `InvalidResponse` when a page repeats an earlier page
request, or is empty while the server reports more rows. GeoServices
REST paging also throws when an object ID repeats. Without object IDs it throws when a page equals the page before it
and that page did not report more rows. WFS paging also throws when a page has
only features whose identifiers were already returned. Other equal pages are kept. Set `MaxPages` for a source that returns neither object
IDs nor a total and may ignore the requested offset. An offline pull detects such a
source by itself.

`QueryAllAsync` and the other full reads therefore fail for a source with more than one page that ignores or refuses
an offset: they never return the first page as if it were everything. To read such a source, ask for all its rows in
one page (`PageSize`) and set `MaxPages` to 1, or select the rows by ID. A server may still send fewer rows than you
ask for, so compare the result with a count query. An [offline pull](offline-sync-core.md#failures) reports the source as failed and
deletes no local row.

Native clients expose provider-specific pagination helpers, and read clients
also implement `IHonuaFeatureQueryClient.QueryPagesAsync` from
`Honua.Sdk.Abstractions` for provider-neutral paging.

| Client | Pagination behavior |
|--------|---------------------|
| WFS | `GetFeaturesAsyncEnumerable` advances `STARTINDEX`; shared queries advance `FeatureQueryRequest.Offset`. Paging stops when `numberMatched` is reached or, when the total is unknown, at the first empty page. |
| GeoServices FeatureServer | `QueryPagesAsync` advances `resultOffset` until a page is empty or every row of an ID selection has arrived, because a server may cap a page without reporting `exceededTransferLimit`. It throws when a source repeats object IDs, or repeats a page that has none. Set `MaxPages` to 1 for a source that ignores `resultOffset`. ID, count, extent and statistics queries read on only while the server reports `exceededTransferLimit`. |
| GeoServices Portal facade | `SearchPagesAsync` advances `start` to the server's 1-based `nextStart` until it is `-1`. It throws when the server names a page that was already read before every match was returned. |
| GeoServices FeatureServer, Arrow | `QueryArrowBatchesAsync` advances `resultOffset` until a page is empty, because an Arrow page does not report whether more rows match. It throws when a page with every field, or a page of distinct rows, repeats. |
| OGC API Features, Arrow | `GetItemsArrowBatchesAsync` advances `offset` until a page is empty. It throws when a page repeats, because OGC API Features does not define `offset` and a server may ignore it. Set `MaxPages` to 1 for such a server. |
| OData | `QueryPagesAsync` follows same-origin `@odata.nextLink` links and throws when a link repeats. When `Top` or `MaxAutoPages` ends the read while rows remain, the last page reports `HasMoreResults`. |
| OGC API Features | `GetItemsPagesAsync` resolves each `rel=next` link against the current page's response URI, rejects cross-origin links and throws when a resolved URI repeats. |
| STAC, OGC API Records | The page methods follow same-origin `rel=next` links and reject cross-origin links. An empty page in the middle is skipped, and a link that repeats throws unless every match was returned. STAC GET search supports numeric `offset` and opaque `next` tokens. |
| Admin catalog lists | `ListServicesAsync` and `ListLayersAsync` read pages until the reported total. They throw when the pages end early or do not advance. |
| Admin alert streams, gRPC attachments, MCP tool list | Each follows the server's cursor and throws when a cursor repeats. |
| gRPC | `QueryPagesAsync` streams features until `IsLastPage` and throws a retryable `HonuaGrpcException` when the stream closes before it. Count, extent and ID queries use unary calls. ID pages advance by the number of IDs returned and reject duplicates. |
| OGC API Processes | `ListJobsAsync` accepts an optional server-side `limit`. The client does not auto-page jobs because the current OGC Processes job list contract does not expose a shared continuation token. |

A read throws after 1,000 empty pages in a row, because the server keeps naming a next page. It also throws after
1,000,000 pages, unless the server reports a total and rows remain, or the native call sets `MaxPages`.

`DownloadReplicaPagesAsync` (gRPC) also stops after `MaxPages`. When pages remain, the last page reports `HasMoreResults`. The server sends at most 500 changes in one page, so a larger `PageSize` is read in pages of 500.

`QueryNextPageAsync` (OData) reads one page from a link. Pass the options of the first page, so that it also refuses a
page that is not in `OutputCrs`.

FeatureServer paging accepts object IDs that are text. A request for object IDs alone needs numeric ones, and throws otherwise.

Honua Server ignores paging parameters on native GeoServices `returnIdsOnly` requests.
For ordered or bounded ID queries, the source API fetches feature pages without
geometry and reads the server's object ID field. This transfers all attributes,
even when callers select fewer fields. The source returns only the IDs.

For gRPC feature queries, omit `Limit` to read all matches. A `Limit` above 2,000
is counted by the client and not sent, because Honua Server rejects a limit above
its maximum record count with `InvalidArgument`. Paged reads ask for one row more
than `Limit`, so they also count a `Limit` of exactly 2,000. For a server with a lower
maximum, set `PageSize` to that maximum and read pages: a `Limit` that is not
below `PageSize` is then also counted by the client.
The server chooses the size of the pages in a gRPC stream. The client splits a page that has more than `PageSize`
features, so a page can have fewer.

The gRPC client returns a stored value that .NET cannot hold as text, so that the other rows stay readable: a decimal
with more than 28 significant digits, or a date such as `infinity`. A date-time outside the years 1 to 9999 is returned as
its number of milliseconds since 1970. In the JSON attributes of the shared model, `NaN` and infinite numbers
are the strings `NaN`, `Infinity` and `-Infinity`. In native gRPC edits, a `DateTime` fills a date-time field and a
`DateTimeOffset` fills a timestamp-with-offset field, which keeps its offset. The server refuses the other pairs.

## Observability

SDK telemetry is intentionally delegated to the standard .NET HTTP and gRPC
instrumentation rather than re-implemented per client. Every REST client is a
typed `HttpClient`, so enabling `AddHttpClientInstrumentation()` (OpenTelemetry)
or `IHttpClientFactory` logging captures request/response spans, status codes,
retries, and timings uniformly across all packages; gRPC clients are likewise
covered by `AddGrpcClientInstrumentation()`. Configure these once on the host and
they apply to every Honua client without SDK-specific wiring.

This delegation is uniform: no client emits its own bespoke `ActivitySource` or
`ILogger` telemetry. Where a protocol multiplexes several logical operations over
one endpoint (for example WFS `GetCapabilities` / `DescribeFeatureType` /
`GetFeature` over a single POST), disambiguate operations from the request URL and
parameters on the transport span rather than a per-client span. Introducing a
uniform SDK-wide `ActivitySource` across every client remains a possible future
enhancement, but the SDK deliberately does not ship one-client-special
instrumentation in the meantime.

## Endpoint coverage

Current typed endpoint coverage is:

| Package | Covered surfaces |
|---------|------------------|
| `Honua.Sdk.Abstractions` | Shared feature query/edit/attachment/stream/source contracts, routing contracts, scene contracts, Console shell/route guard/environment profile contracts, native mTLS trust-state DTOs, and host-neutral plugin manifests. |
| `Honua.Sdk.Admin` | Service listing/settings/protocols, catalog discovery, MapServer/access/time/layer metadata settings, metadata resources and manifests, version/capabilities/compatibility/config, secure connections/encryption, layer publishing/table discovery/styles, migration source scans and artifacts, RBAC roles/permissions, users/effective permissions, alert zones/rules, feature-event replay, streaming subscriber operations, observability, migrations, deploy preflight/plans/operations, and geocoding. |
| `Honua.Sdk.Spec` | Spec validation, plan compilation, apply SSE event streaming, apply cancellation, and cached artifact retrieval over `/v1/spec/*`. |
| `Honua.Sdk.Grpc` | Feature query, streaming feature query, feature edits, and native ProcessService validate/dry-run/submit/get/result/cancel job lifecycle calls. `ExecutePlanAsync` and `ExecutePlanStreamAsync` are proto wrappers that may return `Unimplemented` on current server deployments. |
| `Honua.Sdk.Processes` | OGC API Processes landing page, conformance, process list/detail with pages, async execution submission, job list/status, dismissal, document-mode results, raw results, and typed layer processes. |
| `Honua.Sdk.OgcFeatures` | Landing page, conformance, collections, collection details, queryables, items, item by ID, raw item responses, next-link pagination, create/replace/patch/delete edits, OGC API Tiles, OGC API Styles, OGC API Maps (`IHonuaOgcMapsClient`), OData v4 read/CRUD/delta (`IHonuaODataClient`), WMS 1.3.0, WMTS 1.0.0, temporal history, and real-time feature streams. |
| `Honua.Sdk.OgcFeatures.Wfs` | `GetCapabilities`, `DescribeFeatureType`, `GetFeature`, feature count via hits, custom output handlers, auto-pagination, and WFS-T 2.0 transactions (`IHonuaWfsTransactionClient` + `IHonuaFeatureEditClient`). |
| `Honua.Sdk.GeoServices` | FeatureServer service/layer metadata, query, feature by object ID, count, IDs, extent, statistics, SQL validation, raw query, auto-pagination, layer edit capabilities, and applyEdits/add/update/delete feature edits; plus `/sharing/rest` Portal facade (`info`, `portals/self`, `generateToken`, paged `search`, item/data lookup, and authenticated FeatureServer handle resolution). |
| `Honua.Sdk.Scenes` | Scene list, scene metadata detail, render endpoint resolution, access envelopes, attribution metadata, and offline scene package manifest parsing/validation. |
| `Honua.Sdk.Field` | Provider-neutral form definitions, source-schema-to-form mapping, field validation, visibility rules, calculated fields, duplicate detection contracts, and record workflow transitions. No transport or display behavior. |
| `Honua.Sdk.Geometry` | NTS/ProjNet-backed geometry conversion, CRS parsing/projection, planar geometry analysis helpers, and host-neutral geofence evaluation. |
| `Honua.Sdk.Catalogs` (`Honua.Sdk.Catalogs.Records`) | Records landing page, conformance, record collections, collection details, record search, record detail, raw JSON access, query filters, and same-origin next-link pagination. |
| `Honua.Sdk.Catalogs` (`Honua.Sdk.Catalogs.Stac`) | STAC catalog, collections, collection details, collection item pages, item detail, GET search, POST search, raw JSON/HTTP access, bbox/time/fields/filter parameters, and same-origin next-link pagination. |

Shared read queries are available through `IHonuaFeatureQueryClient` for gRPC,
WFS, GeoServices FeatureServer, and OGC API Features. Shared feature edit
capabilities are available through `IHonuaFeatureEditClient`; gRPC,
GeoServices FeatureServer, OGC API Features, and WFS (via WFS-T 2.0
transactions) advertise write support.
A shared update changes only the attributes and geometry it contains, on every
protocol. OGC API Features receives it as an RFC 7396 JSON Merge Patch; use
native `IHonuaOgcFeaturesPatchClient.PatchItemAsync()` to send your own patch
and `IHonuaOgcFeaturesEditClient.ReplaceItemAsync()` to replace a whole feature.
See [feature edits](feature-edits.md#updates-change-only-what-you-send).

Data-plane geocoding is available through `IHonuaGeocodingClient` and can be
registered independently of admin options via `services.AddHonuaGeocodingClient(...)`
using `HonuaGeocodingClientOptions`. `IHonuaUtilityNetworkTraceClient` in
`Honua.Sdk.Abstractions` is currently a contract-only preview abstraction with
no built-in Honua Server transport implementation.

Shared real-time feed contracts are available through
`IHonuaFeatureStreamClient` in `Honua.Sdk.Abstractions`. The SDK normalizes
connect, reconnect, heartbeat, subscribe, unsubscribe, insert, update, and
delete envelopes with source IDs, feature IDs, timestamps, geometry, attributes,
sequence numbers, and sequence tokens. `FeatureStreamEventProcessor` rejects
duplicate and stale sequence events, and `FeatureStreamEventBuffer` provides
bounded backpressure behavior. `HonuaFeatureStreamClient` in
`Honua.Sdk.OgcFeatures` implements the contract over WebSocket. It keeps events
from the moment a subscription starts, reports events it had to drop, and fails
the connection when the server goes silent. See
[change-event streams](printing-static-temporal-h3-streaming.md).

`Honua.Sdk.Abstractions` also exposes the source-oriented facade used for
cross-provider application code: `SourceDescriptor`, `SourceLocator`,
`SourceQuery`, `IHonuaSource`, and `HonuaSource`. It wraps the existing
query/edit interfaces, normalizes protocol aliases such as
`geoservices-featureserver` to `geoservices-feature-service`, and keeps native
clients available through `IHonuaSource.Protocol<TClient>()`.

`Honua.Sdk.Abstractions.Plugins` exposes the SDK-owned plugin contract surface:
`HonuaPluginManifest`, declared permissions, compatibility and edition gates,
capability flags, safe configuration envelopes, and non-UI extension point
descriptors for field validators, calculated fields, data transformers, and
workflow hooks. Host repos own runtime loading, UI registration, sandboxing,
code signing, marketplace behavior, and map/display integration. See
[Plugin Contracts](plugin-contracts.md).

Source descriptor discovery is provider-aware. `IHonuaSource.GetDescriptorAsync`
returns enriched `SourceDescriptor` metadata when the backing client supports
`IHonuaFeatureDescriptorClient`: GeoServices maps FeatureServer layer metadata,
OGC API Features combines collection metadata with queryables, WFS combines
capabilities with DescribeFeatureType, and gRPC derives schema from query
metadata plus an extent-only query until the proto adds a dedicated schema RPC.

Portal/catalog discovery is available through `IHonuaCatalogClient` in
`Honua.Sdk.Admin.Catalog`. It aggregates existing Honua Server admin service
summaries, FeatureServer service/layer metadata, and metadata resources into
searchable service, layer, group, and saved source descriptor items. Groups and
saved source descriptors are metadata-resource backed until the server exposes
first-class typed catalog endpoints tracked by
`honua-server#869`; display documents remain out of SDK scope.

Public standards catalog discovery is available through
`IHonuaOgcRecordsClient` in `Honua.Sdk.Catalogs` (`Honua.Sdk.Catalogs.Records`).
Use it for OGC API Records landing/conformance, record collection discovery,
record search/detail, and raw JSON access. STAC asset catalog discovery is
available through `IHonuaStacClient` in `Honua.Sdk.Catalogs`
(`Honua.Sdk.Catalogs.Stac`) for catalog, collection, item, and
search semantics. Keep admin catalog, migration inventory, and protocol-native
metadata separate; see [Metadata And Catalog Reads](metadata-catalog-parity.md).

Shared query support is intentionally provider-aware. GeoServices FeatureServer
maps provider-neutral time filters, statistics, group-by, and having clauses to
native query parameters. GeoServices FeatureServer and gRPC map explicit
geometry spatial filters with CRS and spatial relationship values; simple bbox
filters remain available as the cross-provider envelope path. gRPC maps
statistics and group-by through the geospatial proto, but rejects time filters
and having clauses until those contracts exist in the proto. OGC API Features
maps time filters to `datetime` and rejects provider-neutral statistics,
group-by, having, and explicit geometry spatial filters. WFS rejects
provider-neutral time, statistics, and explicit geometry spatial-filter facets
until there is a dedicated shared mapping.

Local geometry analysis lives in `Honua.Sdk.Geometry`. `HonuaPlanarGeometryAnalyzer`
wraps NetTopologySuite for planar distance, area, length, centroid, buffer,
simplify, intersection, containment, overlap, nearest point, nearest vertex, and
envelope operations. ProjNet projection is opt-in through
`PlanarGeometryAnalysisOptions.AnalysisSpatialReference`; planar measurements on
coordinates in a geographic CRS throw by default so callers do not accidentally treat
degrees as meters. True geodesic behavior remains separate from the planar NTS
surface.

Host-neutral geofencing also lives in `Honua.Sdk.Geometry`.
`HonuaGeofenceEvaluator` evaluates current positions and position streams
against NTS boundary geometries with optional planar buffers, proximity
distances, source-query metadata, prepared geometry predicates, and per-track
enter/exit/approach/depart state. It can also consume normalized
`FeatureStreamEvent` sequences, rejecting duplicate or stale stream events before
evaluation. Device sensors, background permissions, notifications, map display,
and platform scheduling remain host-owned. See [Geofencing](geofencing.md).
