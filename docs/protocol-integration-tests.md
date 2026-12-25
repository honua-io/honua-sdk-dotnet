# Protocol Integration Tests

`tests/Honua.Sdk.ProtocolIntegration.Tests` is the SDK-side integration suite
for real Honua Server protocol coverage. Every pull request builds it from
source and runs all of it against the pinned server. Locally it is skipped until
a server image or an external test server URL is configured.

This suite complements, rather than replaces:

- package/unit tests that use deterministic mock HTTP/gRPC handlers;
- `tests/Honua.Sdk.IntegrationTests`, which validates deployed staging on a
  schedule or release path;
- server-side fixture tests in `honua-server`.

## Local Configuration

Start the pinned, seeded server that CI uses, then run the suite against it. The
start command needs Docker and Python 3:

```bash
python3 scripts/honua_test_server.py start --work-dir artifacts/honua --env-file artifacts/honua.env
while IFS='=' read -r name value; do export "$name=$value"; done < artifacts/honua.env
export HONUA_PROTOCOL_INTEGRATION=true

dotnet test tests/Honua.Sdk.ProtocolIntegration.Tests/Honua.Sdk.ProtocolIntegration.Tests.csproj \
  --configuration Release --filter Category=ProtocolIntegration
python3 scripts/honua_test_server.py stop --log-dir artifacts/honua-logs
```

Run against a Testcontainers-managed Honua Server image:

```bash
export HONUA_PROTOCOL_INTEGRATION=true
export HONUA_PROTOCOL_SERVER_IMAGE=ghcr.io/honua-io/honua-server:test-fixture
export HONUA_PROTOCOL_SERVER_PORT=8080
export HONUA_PROTOCOL_SERVER_HEALTH_PATH=/health
export HONUA_PROTOCOL_API_KEY=replace-me
export HONUA_PROTOCOL_SEED_PROFILE=sdk-protocol

dotnet test tests/Honua.Sdk.ProtocolIntegration.Tests/Honua.Sdk.ProtocolIntegration.Tests.csproj --configuration Release
```

Run against an already-started server:

```bash
export HONUA_PROTOCOL_INTEGRATION=true
export HONUA_PROTOCOL_EXTERNAL_BASE_URL=http://localhost:5000
export HONUA_PROTOCOL_API_KEY=replace-me

dotnet test tests/Honua.Sdk.ProtocolIntegration.Tests/Honua.Sdk.ProtocolIntegration.Tests.csproj --configuration Release
```

Common fixture identifiers:

- `HONUA_PROTOCOL_SERVICE_NAME`, default `sdk_integration`
- `HONUA_PROTOCOL_LAYER_ID`, default `0`
- `HONUA_PROTOCOL_WFS_TYPENAME`, default `public:sdk_integration_points`
- `HONUA_PROTOCOL_OGC_COLLECTION_ID`, default `sdk_integration_points`
- `HONUA_PROTOCOL_SCENE_ID`, required for scene tests
- `HONUA_PROTOCOL_SPEC_ID`, required for Spec tests
- `HONUA_PROTOCOL_ROUTE_SERVICE_ID`, required with
  `HONUA_PROTOCOL_ROUTE_LAYER` for routing tests
- `HONUA_PROTOCOL_SERVICE_AREA_LAYER`, optional routing service-area coverage
- `HONUA_PROTOCOL_CLOSEST_FACILITY_LAYER`, optional closest-facility coverage
- `HONUA_PROTOCOL_GEOCODE_TEXT`, required with reverse geocode coordinates for
  geocoding tests
- `HONUA_PROTOCOL_REVERSE_GEOCODE_LATITUDE`
- `HONUA_PROTOCOL_REVERSE_GEOCODE_LONGITUDE`
- `HONUA_PROTOCOL_GEOCODE_LOCATOR`, optional locator name when the server's
  `Geocoding:LocatorName` is not the SDK default `World`
- `HONUA_PROTOCOL_PORTAL_ENABLED=true` (or `HONUA_PROTOCOL_PORTAL_URL`), opt-in live proof for the
  Portal `/sharing/rest` facade against a Honua Server seeded with `tests/seed/portal-compat.yaml`
  (see `honua-server` `docs/gis/PORTAL_FACADE_SEED_CONTRACT.md`); optional
  `HONUA_PROTOCOL_PORTAL_USERNAME` / `HONUA_PROTOCOL_PORTAL_PASSWORD` (org tier),
  `HONUA_PROTOCOL_PORTAL_ADMIN_USERNAME` / `HONUA_PROTOCOL_PORTAL_ADMIN_PASSWORD` (private tier),
  and `HONUA_PROTOCOL_PORTAL_REQUIRED=true` to fail instead of skipping when the read surface returns 404

Write tests always run with the others. They add their own features, delete them again, and require:

- `HONUA_PROTOCOL_FEATURESERVER_EDIT_ADD_ATTRIBUTES_JSON`
- `HONUA_PROTOCOL_FEATURESERVER_EDIT_UPDATE_ATTRIBUTES_JSON`
- `HONUA_PROTOCOL_FEATURESERVER_EDIT_GEOMETRY_JSON`, optional

## CI Lane

The `Contract Conformance (pinned)` job in `.github/workflows/conformance.yml`
runs on every pull request, whatever it changes. It starts one server through
`.github/actions/start-honua-server`, runs the live conformance reads and every
test in this suite against it, and fails when a test fails or fewer than 59
protocol tests are executed. The action reads the WFS type name from the
server's capabilities document.

With no image or URL, all protocol integration facts are skipped with a clear
reason.

## Coverage Matrix

| Client surface | Testcontainers checks |
|----------------|-----------------------|
| Admin | Compatibility, service settings, enabled protocol assertions |
| Catalog | Service listing and service lookup through `IHonuaCatalogClient` |
| Catalog errors | A missing layer that the server reports in a 200 reply is read as missing |
| Console share | Access tier, dependency closure, public link and embed token round-trips, open-data page, export definitions |
| `honua` tool | Forms import and export round-trip, `doctor` probe |
| Geocoding | Forward, reverse, suggest, and batch when geocoder fixture values are configured |
| Spec | Validate canonical spec JSON, plan, apply SSE stream |
| gRPC | Bounded `QueryFeaturesAsync`, geometry omitted |
| WFS | `GetCapabilities`, `DescribeFeatureType`, typed and format-handler `GetFeatures`, hits/count, two-page async enumeration |
| GeoServices FeatureServer | Service/layer info, bounded typed/raw queries, single object-ID lookup, count/IDs, extent, distinct offset pages, exact object-ID batches |
| FeatureServer edits | Add/update/delete round-trip |
| Read-only service | gRPC and FeatureServer discovery list no edits; GeoJSON query attributes equal the database rows |
| OGC API Features | Landing page, core conformance, collections, collection, queryables, bounded typed/raw GeoJSON items, item by id, two-page next-link traversal |
| Scenes | List, metadata get, resolve 3D Tiles-capable scene |
| Routing/NAServer | Metadata, directions, optional service area, optional closest facility |
| GeoServices Portal facade | Opt-in live proof against `tests/seed/portal-compat.yaml`: `info`, `portals/self`, `generateToken` (Unix ms), paged `search` across `public`/`org`/`private` tiers, item lookup, and authenticated FeatureServer query |
| Feature stream | A subscription across dropped connections misses no change of its layer, and a duplicate filter accepts each change once; a stored sequence number or token resumes after its event |
| Branch versions | An edit made in an edit session is in that version and not in the default version |
| Source facade | Equivalent bounded query across gRPC, FeatureServer, WFS, and OGC |

Complete reads of a 50,250-feature layer, writes over every protocol to a layer that each test
creates and deletes, and offline sync with injected faults run in the
[live read, write and sync tests](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/conformance/README.md#live-read-write-and-sync-tests).

The FeatureServer read checks require at least two point features with numeric object IDs.
They request WGS84 for the extent check and verify that returned point coordinates lie inside it.
Paging checks use one feature per page and stop after two distinct IDs; object-ID batches
filter to two requested IDs and exhaust the iterator to detect missing or extra results.

## Server Fixture Contract

The eventual server seed should expose:

- one non-empty service/layer pair with point, line, polygon, object ID, string,
  numeric, temporal, and nullable fields;
- enabled gRPC, FeatureServer, WFS, and OGC API Features for the same data;
- known WFS type name and OGC collection id;
- a writable layer;
- a scene fixture with 3D Tiles endpoint metadata;
- a spec fixture that validates, plans, applies, streams progress, and supports
  cancellation;
- routing fixture metadata if NAServer coverage is expected locally.

The portal checks are skipped until the pinned server's seed provides their fixture.

## Contract Conformance Gate

`tests/Honua.Sdk.Conformance.Tests` is a PR-blocking gate
(`.github/workflows/conformance.yml`) that runs the **shared `geospatial-grpc`
conformance fixtures** against the same **pinned `honua-server`** image and
fails on contract drift. It is the `honua-sdk-dotnet` child (#181) of the
Compatibility Train epic (`geospatial-grpc#18`), and the SDK-side answer to
`honua-server#1238`. See [`conformance/README.md`](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/conformance/README.md) and
[`conformance/PINS.md`](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/conformance/PINS.md) for the full design and pins.

The fixtures are **consumed from `geospatial-grpc`**, never copied here: the CI
job runs `conformance/fetch-fixtures.sh --version <X.Y.Z>` to pull and verify the
pinned release asset (mechanism delivered in `geospatial-grpc#19`). The fixture
version equals the SDK's `Geospatial.Grpc` pin (enforced by
`conformance/check-version.sh`), so a fixture set maps 1:1 to a `geospatial.v1`
schema release.

The suite has two tiers:

- **Schema conformance** (`SchemaConformanceTests`): round-trips every canonical
  FeatureService fixture through the SDK's pinned generated gRPC client and its
  public converter. No server required; runs whenever
  `HONUA_CONFORMANCE_FIXTURES_DIR` points at an extracted bundle. Injected drift
  (renamed/removed field, type/enum change, projection shape change) turns it
  red.
- **Live conformance** (`LiveConformanceTests`): drives the canonical workflows
  through the real protocol clients (gRPC, FeatureServer, WFS, OGC API Features)
  against the pinned server (Testcontainers / external URL via the same
  `HONUA_PROTOCOL_*` variables as above). `HONUA_PROTOCOL_GRPC_BASE_URL` targets
  the h2c gRPC endpoint when it differs from the HTTP base.

### Known-expected-failing server gaps

Already-tracked nightly server gaps are marked known-expected-failing in the
suite — the affected live assertions skip with an explicit `honua-server#NNNN`
reference (never silently, never via blanket `continue-on-error`), so the job is
green and the harness is in place while any new/untracked drift still fails:
`#1166` (temporal), `#1167` (replica), and `#1237` (analysis list/estimate).
The former `#1238` FeatureServer/OGC JSONB projection gap is now a required,
typed live assertion. When another gap lands server-side, drop
its `knownGap` marker so the assertion becomes a required check.

### Recorded pins

[`conformance/PINS.md`](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/conformance/PINS.md)
records the fixture version and the server image.
