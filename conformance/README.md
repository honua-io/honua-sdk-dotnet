# Conformance gate

This directory drives the **contract conformance gate** for the .NET SDK: it
runs the **shared `geospatial-grpc` conformance fixtures** against a **pinned
`honua-server:nightly`** image and fails CI on contract drift. It is the
`honua-sdk-dotnet` child (#181) of the Compatibility Train epic
(`geospatial-grpc#18`).

The motivating regression is `honua-server#1238`: a server-side data-projection
change altered the on-the-wire shape of canonical FeatureServer / OGC responses
and nothing systematically verified that real SDK clients still round-tripped
those payloads. This gate is the mechanism that catches that class of drift at
the SDK boundary.

## How it fits together

- **Fixtures are owned by `geospatial-grpc`**, published as a versioned release
  asset, and consumed here via `fetch-fixtures.sh` (the mechanism delivered in
  `geospatial-grpc#19`). They are **never copied or forked into this repo**.
- A fixture set maps **1:1 to a `geospatial.v1` schema release**, and the SDK's
  generated gRPC client is built against the same `Geospatial.Grpc` package
  version. `check-version.sh` enforces that equality.
- Pins (fixture version + server image digest + known gaps) live in
  [`PINS.md`](PINS.md).

## Files

| File | Purpose |
|------|---------|
| `fetch-fixtures.sh` | Pull + verify a pinned fixture set from the geospatial-grpc release. |
| `check-version.sh` | Assert `FIXTURE_VERSION` equals the SDK's `Geospatial.Grpc` pin. |
| `FIXTURE_VERSION` | The pinned fixture/schema version (currently `1.7.0`). |
| `PINS.md` | Recorded pins: fixtures, server image digest, known-expected-failing gaps. |

## Two-tier conformance suite

The suite lives in `tests/Honua.Sdk.Conformance.Tests/`:

1. **Schema conformance** (`SchemaConformanceTests`) — round-trips every
   canonical FeatureService fixture through the SDK's pinned generated gRPC
   client (`Geospatial.V1.*`) and its public converter
   (`HonuaGrpcProtoConverter`). Strict JSON parsing means a renamed/removed
   field, a changed type, or a dropped enum value fails the parse or loses data
   on conversion. **No server required**, so it runs in the normal CI matrix and
   as the schema half of the gate. Set `HONUA_CONFORMANCE_FIXTURES_DIR` to the
   extracted bundle to run it locally.

2. **Live conformance** (`LiveConformanceTests`) — drives the canonical fixture
   workflows through the real SDK protocol clients (gRPC, GeoServices
   FeatureServer, WFS, OGC API Features) against a pinned, Testcontainers-managed
   `honua-server:nightly`, asserting responses round-trip without drift. This is
   the tier that catches a server-side projection change like #1238. Activated by
   `HONUA_PROTOCOL_INTEGRATION=true` plus a server target, exactly like the
   protocol-integration suite.

### Known-expected-failing server gaps

Already-tracked nightly server gaps are marked **known-expected-failing**: the
affected live assertions skip with an explicit `honua-server#NNNN` reference
(never silently, never via blanket `continue-on-error`), so the job stays green
and the harness is in place, while any **new/untracked** drift still fails the
gate. When a gap lands server-side, remove its `knownGap` argument and the
assertion becomes a required check. See
`tests/Honua.Sdk.Conformance.Tests/ConformanceKnownGaps.cs` and `PINS.md`.

## Run it locally

```bash
# 1. Pull the pinned fixtures.
conformance/fetch-fixtures.sh --version 1.7.0 --dest conformance/.fixtures

# 2. Schema conformance (no server).
export HONUA_CONFORMANCE_FIXTURES_DIR="$PWD/conformance/.fixtures"
dotnet test tests/Honua.Sdk.Conformance.Tests/Honua.Sdk.Conformance.Tests.csproj \
  --configuration Release --filter "FullyQualifiedName~SchemaConformanceTests"

# 3. Live conformance against the pinned server (see docs/protocol-integration-tests.md).
python3 scripts/honua_test_server.py start --work-dir artifacts/honua --env-file artifacts/honua.env
while IFS='=' read -r name value; do export "$name=$value"; done < artifacts/honua.env
export HONUA_PROTOCOL_INTEGRATION=true
dotnet test tests/Honua.Sdk.Conformance.Tests/Honua.Sdk.Conformance.Tests.csproj \
  --configuration Release --filter "FullyQualifiedName~LiveConformanceTests"
python3 scripts/honua_test_server.py stop --log-dir artifacts/honua-logs
```

To verify fixture payloads with the bundled buf harness (no repo checkout),
supply a schema descriptor built from the matching geospatial-grpc tag:

```bash
# in a geospatial-grpc checkout at the matching tag:
buf build -o image.binpb
# then:
CONFORMANCE_IMAGE=image.binpb conformance/.fixtures/run.sh
```

## Shared SDK scenarios

`tests/Honua.Sdk.SharedScenarios.Tests` runs the scenarios that every Honua SDK shares. The scenario list, the
seeded data, the answer key and the checker live in honua-server under `tests/sdk-conformance/`.
`.github/workflows/sdk-conformance.yml` pins them by commit. A pull request runs the tier `pr`, `nightly.yml` runs the
tier `nightly`, and a release candidate runs the tier `candidate` on the published packages: see `docs/release.md`.

The runner reads the list, runs every combination that applies to this SDK, and writes what a caller observed. The
suite's checker decides from those observations what passes. A scenario that throws is recorded as failed with its
message, and the run continues. One combination is one entry in the results file.

The offline scenarios keep rows and queued edits in files and open them again for every synchronization, as an
application does after a restart. They use a clock that only the scenario moves. A scenario that needs something the
SDK does not offer fails with that reason, and a scenario without a runner fails the test.

To run it locally, start the environment from a honua-server checkout at the pinned commit:

```bash
python3 tests/sdk-conformance/environment.py start --state-dir /tmp/sdk-conformance --tier pr
```

Then, in this repository:

```bash
export SDK_CONFORMANCE_ENVIRONMENT=/tmp/sdk-conformance/environment.json
export SDK_CONFORMANCE_RESULTS="$PWD/artifacts/sdk-conformance/results.json"
dotnet test tests/Honua.Sdk.SharedScenarios.Tests --configuration Release
```

Without `SDK_CONFORMANCE_ENVIRONMENT` the test is skipped.

## Live read, write and sync tests

The tests in the `Live` folder of the same project use the same environment and assert their result themselves. The
`Live Reads, Writes and Offline Sync` job runs them on every pull request:

- Reads: count, id list, every page and an offline pull of the 50,250-feature layer over gRPC, GeoServices REST, OGC
  API Features and WFS, compared with the answer key of the suite.
- Writes: each test imports and publishes its own layer, edits it over one protocol, reads it back over another and
  deletes the layer. An edit that a protocol cannot do must raise `NotSupportedException`.
- Offline sync: generated histories of edits and faults, run by the offline engine against the server.
  `tests/Honua.Sdk.Offline.Tests` plays 10,000 of them in memory, and `nightly.yml` one million. Set `HONUA_OFFLINE_HISTORIES` to play more and
  `HONUA_OFFLINE_HISTORY_SEED` to start at another seed. A failure prints the smallest history that still fails.

```bash
dotnet test tests/Honua.Sdk.SharedScenarios.Tests --configuration Release --filter Category=Live
```

`SDK_CONFORMANCE_REQUIRED=true` makes them fail instead of skip when there is no environment.

## Bumping the pins

- **Fixtures / schema:** update `conformance/FIXTURE_VERSION` and the
  `Geospatial.Grpc` package version in `Directory.Packages.props`
  together; `check-version.sh` rejects a mismatch.
- **Server image:** update the server fields in `certification/candidate-pins.json`
  and the table in `PINS.md`.

## Moving compatibility canary

Pull requests and trunk pushes always use the committed pins above.
`.github/workflows/nightly.yml` tests those pins too, and additionally resolves the newest `geospatial-grpc` release that
contains conformance fixture assets and the current official
`honua-server:nightly` digest/revision. It runs the same schema and live suites
without changing committed pins. The workflow supplies the resolved candidate
through `HONUA_CONFORMANCE_EXPECTED_FIXTURE_VERSION`; local runs omit that
override and continue to require the committed pin.

The lane uploads a 90-day `nightly-evidence-*` artifact containing
the committed and candidate pins plus per-surface outcomes. Test drift creates
or updates one GitHub issue with the failing schema, live or protocol surface. Fixture and
package publication are checked independently: for example, alpha.3 fixtures
may exist before a matching `Geospatial.Grpc` package is published. That is
reported as distribution drift even if the older SDK can parse the fixtures,
because the fixture pin cannot be promoted safely yet.

Pin promotion is always explicit. After a successful canary with a matching
published package, use its evidence artifact to update the fixture/package and
server pins in a reviewed pull request, then let the deterministic gate certify
the promoted values. The canary never writes pin changes itself.
