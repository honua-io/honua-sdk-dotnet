---
type: guide
title: "Start with gRPC and cloud-native files"
description: "Use gRPC for authenticated live data and edits, and PMTiles, GeoParquet and COG through the CDN for public and read-heavy data."
---
# Start with gRPC and cloud-native files

Build new Honua applications and finish customer migrations on the native path:
**gRPC for authenticated, live and edited data**, plus **cloud-native files for
public and read-heavy data**. The shared protobuf contract lives in
[geospatial-grpc](https://github.com/honua-io/geospatial-grpc).
This follows the founder direction recorded in [ADR-0087](https://github.com/honua-io/honua-server/pull/7555).

## Live queries and edits in .NET

Start with the [60-second gRPC hello](quickstart.md#60-second-hello-features)
using `Honua.Sdk.Grpc`. `HonuaGrpcClient` implements feature queries, streaming
and `ApplyEditsAsync`; use the native gRPC implementation of the shared feature
abstractions for new read/write applications. Point it at the deployment's HTTPS
URL for authenticated remote connections; local Compose h2c is a development
configuration. See [authentication](authentication.md) and
[feature edits](feature-edits.md).

### gRPC transports

`HonuaGrpcClientOptions.Transport` (or `HonuaSdkOptions.GrpcTransport`) selects the wire
transport:

| Value | Behaviour |
| --- | --- |
| `Automatic` (default) | gRPC-Web for `https` addresses, native gRPC for `http` addresses. |
| `GrpcWeb` | gRPC-Web over HTTP/1.1 or later. Needed behind an edge that carries only gRPC-Web, which answers native gRPC with HTTP 426. |
| `Native` | Native gRPC over HTTP/2, such as the server's HTTP/2 cleartext listener (port 18081 in the server quickstart). |

The automatic choice follows the address scheme only; the SDK never switches transport after a
failed call. The server accepts gRPC-Web on every endpoint, so `https` addresses work whether or
not HTTP/2 reaches the server. An `https` endpoint that accepts only native gRPC, such as a proxy
in front of the HTTP/2 listener that does not pass gRPC-Web, needs `Transport = Native`. A handler
from `PrimaryHttpMessageHandlerFactory` sits below the gRPC-Web layer, so with gRPC-Web it sees
gRPC-Web requests (`application/grpc-web` content). Unary and server-streaming calls (`QueryFeaturesStreamAsync`,
`QueryPagesAsync`, `ExecutePlanStreamAsync`) work over gRPC-Web. Client and bidirectional
streaming do not; no SDK call uses them.

Responses up to 16 MiB are accepted by default, matching the server's default send limit
(`Grpc:MaxSendMessageSize`). If the server raises that limit, raise
`HonuaGrpcClientOptions.MaxReceiveMessageSize` to match, or set it to `null` for no limit.

Statistics and group-by queries are not available over gRPC: `QueryCapabilities.SupportsStatistics`
and `SupportsGroupBy` report `false`, and the shared `QueryAsync` fails with
`NotSupportedException` before calling the server. Enable the GeoServices FeatureServer client
(`UseGeoServices`) for aggregates, or route queries through `IHonuaFeatureGateway`, which sends
them to a provider that supports them when `FeatureSource.Protocol` is not set.

`Honua.Sdk.Grpc` is **not supported in browser/WASM**; preserve the
[browser support matrix](browser-wasm-support.md). Browser applications use the
JavaScript gRPC-Web setup below, or a .NET service with native gRPC behind a
browser-facing application boundary. Installing the .NET package does not add
browser gRPC-Web support.

## Browser setup: gRPC-Web

Browsers use gRPC-Web rather than a native HTTP/2 gRPC channel. The JavaScript
SDK uses the Connect libraries with the **gRPC-Web transport**; this does not
require or imply support for the separate Connect protocol.

```bash
npm install @honua/sdk-js @bufbuild/protobuf@^2 @connectrpc/connect@^2 @connectrpc/connect-web@^2
```

Configure the deployment's HTTPS gRPC-Web endpoint and allow the application's
origin, authorization headers and gRPC-Web response headers in its CORS policy.
Use a short-lived user access token from your sign-in flow; never ship an admin
key in a browser bundle. Replace these deployment-specific values before running:

```ts doc-test=compile
import { HonuaClient } from "@honua/sdk-js/honua";

const client = new HonuaClient({
  baseUrl: "https://your-honua-server.example",
  transport: "grpc-web",
  bearerToken: "<short-lived-user-access-token>",
});
const page = await client.queryFeatures({
  serviceId: "parcels",
  layerId: 0,
  where: "1=1",
  outFields: ["*"],
  returnGeometry: true,
  resultRecordCount: 10,
});
console.log(page.features);
```

The endpoint must actually expose gRPC-Web; an ordinary REST endpoint or an
HTTP/2-only native gRPC listener is insufficient. Configure token renewal through
the SDK's auth provider for a long-running session. Setting `transport` explicitly
matters: the JavaScript client's default remains REST for existing applications.

## Public files and private snapshots

Ordinary gRPC calls are POST requests and are not CDN-cacheable. Publish public,
read-heavy data as versioned files, then use a format-aware reader that requests
only the needed byte ranges through the CDN:

| Data | Native file | Reader |
| --- | --- | --- |
| Map tiles | PMTiles | PMTiles-capable map renderer |
| Vector extracts and analytics | GeoParquet | GeoParquet / Arrow tooling |
| Raster imagery | Cloud Optimized GeoTIFF (COG) | COG-aware raster reader |

Configure object storage and the CDN to support HTTP range requests (including
`206 Partial Content` and `Content-Range`), preserve the file bytes, and allow
browser CORS access where needed. A plain full-file download is still possible;
partial reads depend on the reader and the file's layout.

For private files, authorize the user first and return a short-lived **signed
URL** scoped to the permitted object. The reader uses that URL for its range
requests. Keep private responses out of shared public caches unless the CDN
enforces the same authorization; configure signing, cache keys and expiry with
the deployment operator. Refresh the signed URL when it expires, including
during multi-request reads, and do not put it in logs or source control.

**Reader limitation:** the current JS SDK COG integration rejects URLs containing
query parameters, including typical presigned URLs. Its COG example therefore
cannot read those private objects directly. Choose a COG reader that supports
your signed URLs; do not remove their signatures or make private data public to
work around this restriction.

After edits, regenerate the affected files and publish a new immutable version
(for example a generation-specific object key). Update the application's catalog
or manifest only after publication succeeds; acquire a new signed URL for that
version. A signed URL controls access, not freshness. An old file does not change
when the live layer changes. Keep gRPC as the source for current authorized
reads and writes while a new snapshot is being built.

For Cloud-Optimized GeoTIFFs (COG) and Arrow streaming in .NET, install
`Honua.Sdk.Cog` (`IHonuaCogClient` / `HonuaCogSession`) and `Honua.Sdk.Arrow`.
For PMTiles map tiles and standalone GeoParquet files, use a format-aware reader
in your application host; `Honua.Sdk.Grpc` is the live feature and process client.

## Compatibility during coexistence

OGC API and GeoServices REST clients remain supported for third-party tools and
existing Esri clients that cannot yet migrate. Their examples demonstrate
**compatibility**, not the target architecture for a new Honua application.
Keep them during coexistence, then move application data access to gRPC and
cloud-native files. Control-plane administration and capabilities outside the
feature data path retain their own documented contracts.
