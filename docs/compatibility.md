---
type: reference
title: "Compatibility policy"
description: "The two contracts this SDK treats separately - the public API surface and the server protocol - and what counts as a breaking change to each."
resource: "https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/COMPATIBILITY.md"
tags: [compatibility, versioning, policy]
---
# Compatibility Policy

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

This SDK treats compatibility as two separate contracts: server compatibility
for runtime behavior and package API compatibility for released .NET packages.
For the formal SemVer, 2-minor `[Obsolete]` deprecation window,
and additive-facet interface rule, see
[COMPATIBILITY.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/COMPATIBILITY.md).

## Server Compatibility Matrix

| SDK package baseline | Honua Server baseline | Release channel policy | Admin API major | Admin API base path |
|----------------------|-----------------------|--------------------------|-----------------|---------------------|
| `1.x` | `2026.1.0-0` or newer | Advisory only | `1` | `/api/v1/admin` |

The server baseline is derived, not chosen. `release/sdk-capability-baseline.json`
declares `minimumServerVersion: first-release`, and the honua-release
[baseline rule](https://github.com/honua-io/honua-release/blob/trunk/docs/SDK-SERVER-BASELINE-RULE.md)
maps a first-release baseline to `2026.1.0-0`, the least SemVer identity of the
first honua-server release line: its candidates (`2026.1.0-rc.N`), the release
and every later server qualify. `ServerFloorBaselineTests` fails when the
baseline file, `HonuaAdminCompatibility.MinimumSupportedServerVersion` and this
table disagree.

`Honua.Sdk.Admin` evaluates this matrix through
`HonuaAdminCompatibility.Evaluate()` and `IHonuaAdminClient.CheckCompatibilityAsync()`.
A server is unsupported when it omits compatibility metadata, reports a lower
server version, changes the control-plane
API major, changes the admin base path, or marks the advertised control-plane
API as deprecated.

Batch geocoding matches each answer to its address by the `OBJECTID` it was sent
with, as candidate `2026.1.0-rc.2` and every later server return it. Earlier
builds count their results from zero. `HonuaGeocodingClient` accepts that when
every record is answered and the numbers run from zero without a gap. It refuses
any other reply instead of returning the coordinates of another address.

Release channels such as `nightly`, `dev`, `alpha`, `preview`, `beta`, `rc`,
`stable`, and `lts` describe the server build. They are advisory: neither an
unknown nor an empty channel rejects a server that satisfies the version and
API requirements. The public `MinimumSupportedReleaseChannel` member retains
its value as advisory metadata for existing clients.

## 2026.1 Source-Import Support Matrix

GeoServices REST service/layer import through `Honua.Sdk.GeoServices` is qualified only
for the supported representations in the
[source-import certification](sdk-certification.md#import-fidelity-for-20261).
Package API availability alone does not establish lossless import support.
The [2026.1 acceptance ruling](https://github.com/honua-io/honua-sdk-dotnet/issues/341#issuecomment-5883909477)
records these explicit limits:

| Representation | Certification cell | 2026.1 support | Reason |
| --- | --- | --- | --- |
| Live attachments | `data.attachments` | **Not supported in 2026.1** | The pinned server's supported publishing API cannot author an attachment-enabled source; `hasAttachments=false`. Attachment list/download APIs and SDK tests do not qualify a live lossless import. |
| Subtypes | `schema.subtypes` | **Not supported in 2026.1** | The supported publishing/field-configuration APIs cannot author layer subtype definitions. Preserving authored subtype JSON in an SDK fixture does not prove a live subtype round-trip. |
| True curves | `geometry.true-curves` | **Not supported in 2026.1** | The pinned source advertises `supportsTrueCurve=false` and cannot author `curvePaths`/`curveRings`. Linearized geometry is not lossless curve preservation. |

These are documented unsupported findings for 2026.1. Source authoring support
and lossless round-trip qualification are deferred to 2026.2 by the ruling;
2026.2 support is not certified here. The recorded source-import receipt remains
41 pass / 0 fail / 3 released, with the three rows retained as `released`, never
counted as passes. The full 44-cell certification must be rerun on the release
candidate, retaining all 41 passing and 3 released cells, with the rest of the
SDK evidence.

## 2026.1 Protocol Support Limits

**OGC API Tiles is not supported in the .NET SDK for 2026.1.** `Honua.Sdk`
1.12.0, the package pinned for the 2026.1 release, has no OGC API Tiles client
([#405](https://github.com/honua-io/honua-sdk-dotnet/issues/405)). Use the
JavaScript or Python SDK, or request tiles over HTTP directly. The honua-release
installed-client matrix keeps `nuget-sdk-ogc-tiles` as a declared blocked cell
with target `2026.1.x` (founder decision D6, 2026-10-26).

## Package API Compatibility Gate

CI packs the last stable release and the current checkout, then compares the
packages with `Microsoft.DotNet.ApiCompat.Tool`. Breaking changes that are
already on `trunk` are listed but do not fail the check. A breaking change that
the pull request introduces fails it, unless the pull request title carries the
breaking-change mark:

```text
fix(ai)!: validate the origin of each client
```

The run attaches the full list as the `api-differences` artifact. There are no
suppression files; the check fails if `eng/api-compat` exists.

The gate runs for:

- Pull requests and pushes in `.github/workflows/api-compat.yml`.
- Package publish dry runs and tag publishes in
  `.github/workflows/publish-dotnet-sdk.yml`. A release tag with breaking changes
  must have a higher major version than the last stable release.

Run the same check locally with:

```bash
scripts/validate-api-compat.sh origin/trunk
```

Locally, the commit messages since `origin/trunk` declare the change. The list is
written to `artifacts/api-compat/differences.md`.

Avoid breaking public API changes unless the release plan accepts them. When the server
compatibility baseline changes, update `HonuaAdminCompatibility`, the
compatibility matrix tests, and this document in the same pull request.
