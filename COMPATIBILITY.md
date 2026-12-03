# Compatibility and Upgrade Policy

This document defines the versioning, deprecation, and upgrade-safety contract
for all `Honua.Sdk*` NuGet packages in this repository.

For the Honua Server compatibility matrix, `/api/v1/admin/capabilities` runtime
floor, and historical 2026.1 protocol notes, see
[docs/compatibility.md](docs/compatibility.md). For breaking-change upgrade
steps from `5.x` to `6.0.0`, see [docs/migration-6.0.md](docs/migration-6.0.md).

## Lockstep Versioning and Release Cadence

All 20 `Honua.Sdk*` packages (the `Honua.Sdk` umbrella meta-package, 18 library
packages, and the `Honua.Sdk.Cli` tool) ship in lockstep from a single version
source (`HonuaSdkVersion` in [`Directory.Build.props`](Directory.Build.props),
managed by Release Please via
[`.release-please-manifest.json`](.release-please-manifest.json)) and follow
[Semantic Versioning 2.0.0](https://semver.org/):

- **Patch (`6.x.Y`):** Bug fixes, security updates, and internal hardening
  only. Zero source, binary, or wire-level breaking changes.
- **Minor (`6.X.0`):** Backward-compatible additive types, methods, facets,
  options properties, and `[Obsolete]` deprecations. Existing binaries and call
  sites continue to compile and run without edits.
- **Major (`X.0.0`, e.g., `6.x` -> `7.0.0`):** Intentional breaking removals or
  behavioral changes, gated by a mandatory deprecation window and paired with a
  versioned migration guide under `docs/migration-<major>.0.md`.

Pre-release packages (`*-rc.N`, `*-beta.N`) are published to GitHub Packages
only; stable tags publish the complete package inventory to both `nuget.org`
and GitHub Packages (see [docs/release.md](docs/release.md)).

## Mandatory 2-Minor Deprecation Window

Before removing or incompatibly replacing any public type, interface, method,
property, event, constructor, or enum member across major cuts (`6.x` ->
`7.0.0`), the member must remain functional across **at least two consecutive
minor releases**:

1. **Minimum lifetime:** An API deprecated in `6.1.0` stays functional
   throughout `6.1.x` and `6.2.x`, and cannot be removed before the next major
   release (`7.0.0`) after at least two minor releases have shipped.
2. **Non-breaking `[Obsolete]` attribute:** Mark deprecated symbols with
   `[Obsolete("Deprecated in <version>. Use <Replacement> instead.", error: false)]`
   so callers receive actionable compiler warnings naming the exact replacement
   without breaking builds on upgrade. Do not set `error: true` during the minor
   deprecation window.
3. **Behavioral preservation:** Forwarding shims and deprecated overloads must
   preserve existing runtime behavior throughout the deprecation window so
   upgrading between minors remains drop-in safe.
4. **Release notes and migration tracking:** Record every new deprecation in
   `CHANGELOG.md` and in the
   [Active Deprecations and Migration Table](#active-deprecations-and-migration-table)
   below before the minor release ships.

## Additive-Facet Interface and C# API Rules

Every public change across `src/Honua.Sdk*` follows four structural rules that
keep minor upgrades source- and binary-compatible:

1. **Additive-facet interface rule:**
   - **Never add required members to an existing shipped public interface.**
     Adding an abstract method or property breaks downstream implementations,
     decorators, and test doubles.
   - Expose new protocol or admin surfaces as dedicated **additive facet
     interfaces** (for example, `IHonuaAdminWebhookChannelsClient`,
     `IHonuaAdminSchedulesClient`, `IHonuaAdminMigrationClient`,
     `IHonuaVersionManagementClient`, `IHonuaTerrainClient`,
     `IHonuaVectorTileServerClient`) registered independently via DI
     (`AddHonua*`) and composed where appropriate.
   - When an existing shipped interface genuinely needs an optional additive
     capability, provide a backward-compatible default interface member only
     when `scripts/validate-api-compat.sh` confirms compatibility with the
     shipped baseline and existing implementers remain valid without code
     changes.
2. **Options and request classes with `init` / optional properties:**
   - Extend existing client configuration and request contracts by adding
     optional properties (`{ get; init; }` or `{ get; set; }`) with
     backward-compatible defaults on options/request classes (inheriting
     `HonuaAuthenticatedClientOptionsBase` or `HonuaClientOptionsBase` for
     client options).
   - Never rename existing parameters on public methods or constructors
     (enforced by `--enable-rule-cannot-change-parameter-name`), never reorder
     parameters, and avoid changing existing optional parameter default values.
     Prefer additive overloads when new call-site arguments are needed.
3. **NativeAOT and trim compatibility:**
   - Public REST/JSON clients must remain 100% NativeAOT- and trim-safe with
     source-generated `JsonSerializerContext` serialization and zero runtime
     reflection, validated by the `Browser WASM Trim Safety` CI workflow.
4. **Wire and protocol compatibility:**
   - **gRPC (`geospatial.v1`):** `Honua.Sdk.Grpc` targets the vendor-neutral
     `geospatial.v1` protobuf contract owned by
     [geospatial-grpc](https://github.com/honua-io/geospatial-grpc). Wire
     evolution is strictly additive (field numbers and wire types are never
     reused or retyped) and verified by `tests/Honua.Sdk.Conformance.Tests`
     (`Conformance Gate`).
   - **Honua Server control plane (`/api/v1/admin`):** `Honua.Sdk.Admin`
     validates `/api/v1/admin/capabilities` through
     `HonuaAdminCompatibility.Evaluate()` and
     `IHonuaAdminClient.CheckCompatibilityAsync()` against the floor derived
     from [`release/sdk-capability-baseline.json`](release/sdk-capability-baseline.json)
     and verified by `ServerFloorBaselineTests`.

## Active Deprecations and Migration Table

The following `[Obsolete]` compatibility aliases are active in the `6.x` line
(see [docs/migration-6.0.md](docs/migration-6.0.md) for removals completed in
`6.0.0`):

| Deprecated API | Deprecated In | Replacement | Earliest Removal |
|---|---|---|---|
| `Honua.Sdk.Grpc.Models.QueryRelatedRecordsRequest.ObjectIds` | `6.1.0` | `QueryRelatedRecordsRequest.Ids` | `7.0.0` (after 2 minors) |
| `Honua.Sdk.Grpc.Models.QueryRelatedRecordsRequest.OutFields` | `6.1.0` | `QueryRelatedRecordsRequest.Fields` | `7.0.0` (after 2 minors) |
| `Honua.Sdk.Grpc.Models.QueryRelatedRecordsRequest.ReturnGeometry` | `6.1.0` | `QueryRelatedRecordsRequest.IncludeGeometry` | `7.0.0` (after 2 minors) |
| `Honua.Sdk.Grpc.Models.QueryRelatedRecordsRequest.OutSr` | `6.1.0` | `QueryRelatedRecordsRequest.OutputCrs` | `7.0.0` (after 2 minors) |
| `Honua.Sdk.Admin.IHonuaAdminStylesClient` *(doc-deprecated)* | `6.x` | `Honua.Sdk.OgcFeatures.Styles.IHonuaOgcStylesClient` | `7.0.0` (after 2 minors) |

## Contract-Only Preview Surfaces

The following interfaces live in `Honua.Sdk.Abstractions` as host-implemented
contracts without a built-in Honua Server HTTP/gRPC client implementation yet:

| Contract | Status | Notes |
|---|---|---|
| `Honua.Sdk.Abstractions.UtilityNetworks.IHonuaUtilityNetworkTraceClient` | Contract-only preview | No server trace endpoint is shipped yet; applications or host adapters supply concrete implementations. Evaluated for concrete transport or removal in `7.0.0`. |

## Automated Upgrade Guardrails in CI

Pull request CI (`.github/workflows/ci.yml`) and the release workflow
(`.github/workflows/publish-dotnet-sdk.yml`) enforce four automated gates:

- **Binary and source API compatibility (`scripts/validate-api-compat.sh`):**
  Packs every shipped library package declared in
  [`eng/shipped-packages.txt`](eng/shipped-packages.txt) from the baseline ref
  and current checkout, then runs `Microsoft.DotNet.ApiCompat.Tool`
  (`--run-api-compat --enable-rule-cannot-change-parameter-name`) with
  explicit, reviewed suppression baselines under `eng/api-compat/*.xml`.
- **Roslyn PublicAPI analyzers (`PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt`):**
  [`Directory.Build.targets`](Directory.Build.targets) attaches
  `Microsoft.CodeAnalysis.PublicApiAnalyzers` to all 19 library packages with
  `TreatWarningsAsErrors=true`. Any unapproved public addition (`RS0016`),
  removal (`RS0017`), or nullability annotation change (`RS0036`) fails both
  local builds and CI. See [docs/public-api-approval.md](docs/public-api-approval.md).
- **Release baseline promotion (`scripts/promote-public-api.py`):**
  Before cutting a release, promote all reviewed `PublicAPI.Unshipped.txt`
  additions and `*REMOVED*` entries into sorted, deduplicated
  `PublicAPI.Shipped.txt` baselines and reset every `PublicAPI.Unshipped.txt`
  to its clean `#nullable enable` header.
- **Wire conformance and trim safety:**
  `Conformance Gate` verifies `geospatial.v1` protocol fixtures and
  `Browser WASM Trim Safety` verifies reflection-free trimming across the
  browser-safe package graph.

### Local Verification Commands

```bash
# Build all packages with Roslyn PublicAPI and code-quality analyzers as errors
dotnet build Honua.Sdk.sln --configuration Release /p:TreatWarningsAsErrors=true

# Validate binary and source compatibility of all shipped packages against origin/trunk
scripts/validate-api-compat.sh origin/trunk

# Check whether any package has unpromoted PublicAPI.Unshipped.txt entries
python3 scripts/promote-public-api.py --check

# Promote PublicAPI.Unshipped.txt entries into PublicAPI.Shipped.txt before a release cut
python3 scripts/promote-public-api.py --apply

# Run repository gate and script unit tests
python3 -m unittest discover -s scripts/tests -p 'test_*.py'
```
