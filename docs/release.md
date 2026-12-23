# .NET SDK Release and NuGet Publishing

The SDK packages share one version source in `Directory.Build.props`.
Release Please updates the `HonuaSdkVersion` property when it opens a release
PR.

## Packages

The publish workflow builds and packs:

- `Honua.Sdk.Abstractions`
- `Honua.Sdk.Admin`
- `Honua.Sdk.Processes`
- `Honua.Sdk.Geometry`
- `Honua.Sdk.Spec`
- `Honua.Sdk.Grpc`
- `Honua.Sdk.GeoServices`
- `Honua.Sdk.Scenes`
- `Honua.Sdk.Field`
- `Honua.Sdk.OgcFeatures`
- `Honua.Sdk.Catalogs`
- `Honua.Sdk.Offline`
- `Honua.Sdk.ConsoleShare`
- `Honua.Sdk.Coverages`
- `Honua.Sdk.Arrow`
- `Honua.Sdk.Cog`
- `Honua.Sdk.AI`
- `Honua.Sdk.Cli` (.NET tool package)
- `Honua.Sdk`

## Release Flow

1. Merge changes to `trunk` using conventional commits.
2. Let the Release Please workflow open or update the release PR.
3. Confirm the release PR includes `Directory.Build.props`,
   `.release-please-manifest.json`, and `CHANGELOG.md`.
4. Run the `Publish .NET SDK Packages` workflow manually with `dry_run=true`.
   This builds, tests, validates API compatibility, audits dependencies, packs,
   and runs package install smoke without publishing.
5. Merge the release PR so Release Please creates the tag named
   `dotnet-sdk-v<PackageVersion>`.
   Example: `dotnet-sdk-v1.0.0`.

Before a release tag is created, configure a nuget.org **Trusted Publishing**
policy for owner `makanikai`, repository `honua-io/honua-sdk-dotnet`, workflow
`publish-dotnet-sdk.yml`, environment `public-nuget`, and package glob
`Honua.Sdk*`. No long-lived `NUGET_API_KEY` or author-signing secret exists or
may be created. The publish job uses its `id-token: write` permission and the
pinned `NuGet/login` action to exchange its GitHub OIDC identity for a
short-lived key; an empty exchange fails closed before any registry mutation.
The pinned **stable** `Geospatial.Grpc` version must also be available from
nuget.org. The environment must
allow only selected `dotnet-sdk-v*` tags, require a reviewer, and disallow admin
bypass. The dependency preflight runs before package construction; the
short-lived credential is resolved only inside the protected publish job and
is validated before any registry mutation. The workflow never prints the
credential. Account/package scope is finally proven by the first push.

The tag version must match the MSBuild `PackageVersion` resolved from the SDK
projects, the tag commit must be contained in `origin/trunk`, the publication
gate must pass, and required staging integration must pass. The workflow fails before publishing if any of
those bindings fail. Library packages contain only `net11.0` assets. CI runs the test
projects, CLI, and browser sample on .NET 11. Release build and publish jobs use the exact .NET SDK
`11.0.100` so a rerun cannot silently select a newer feature-band SDK.

## Shared scenarios on a release candidate

After the packages of a candidate are on nuget.org, run every shared scenario on
them, from the tag of the release:

```bash
gh workflow run sdk-conformance.yml --ref dotnet-sdk-v<version> -f tier=candidate \
  -f package-version=<version> -f server-image=sha256:<digest>
```

The run builds the scenarios against the published packages instead of the source
and records the package version in its results.

## Merge and publication gates

`Merge Gate`, the last job of `.github/workflows/ci.yml`, is the one check to
require for merge. It fails when a gating job failed, was skipped or never ran.
It needs every other job in that workflow, then waits for the jobs of the other
workflows that `.github/merge-gate.v1.json` lists. That file also gives the
reason for each pull request workflow that does not gate. A test job fails when
it executes no test. After you rerun a failed job in another workflow, rerun
`Merge Gate` too.

`.github/workflows/nightly.yml` runs the live suite from the source on `trunk`,
against the pinned server and against the newest one. It also runs the shared
SDK scenarios at the tier `nightly`, the live read, write and sync tests, and one
million generated histories of offline sync. A failure other than in a shared
scenario opens or updates the issue
`Nightly live suite is failing`, and a passing run closes it. The pinned server,
the live tests and the histories have two effects:

- Packages cannot be published when one of them failed in the last run, or when
  that run is older than 36 hours.
- After 24 hours of failure, `Merge Gate` fails for every pull request except one
  that closes that issue. If you link the issue after the check ran, rerun
  `Merge Gate`. After the fix merges, run the suite again:
  `gh workflow run nightly.yml --ref trunk`.

`Publication Gate` in `publish-dotnet-sdk.yml` checks the nightly result and the
`Merge Gate` of the commit it publishes. It also runs in a dry run. The release
workflow makes the same check before it dispatches the publication. When it
refuses because of the nightly run, rerun it after a passing nightly run. When the
release commit itself is red, leave that version unpublished and release the fix as
the next version.

## Version bumps

The SDK follows standard [SemVer](https://semver.org/):

- **Patch** (`1.0.x`) -- bug fixes and internal changes with no public-API
  movement. Driven by `fix:` commits.
- **Minor** (`1.x.0`) -- additive public surface (new types, new methods,
  new options). Driven by `feat:` commits. Must remain source- and
  binary-compatible with the previous minor.
- **Major** (`x.0.0`) -- intentional breaking change. Must include a
  `BREAKING CHANGE:` footer or `!` suffix on the conventional-commit type, and
  is coordinated across the wider Honua SDK fleet.

Breaking changes for the next major collect in numbered previews. While
`release-please-config.json` has `"prerelease": true`, each release pull request
proposes the next preview: `8.0.0-preview.1`, then `8.0.0-preview.2`, and so on.
Previews publish to GitHub Packages only. When the breaking changes have landed,
set `"prerelease": false`, and the next release pull request proposes the stable
`8.0.0`. Set it back to `true` before the next breaking change lands.

## Publishing Targets

- Stable versions publish to both nuget.org and GitHub Packages. Before the
  first mutation, the workflow audits every exact coordinate on both feeds.
  Absent coordinates are eligible for publication, semantically identical
  payloads are safe to resume, and an occupied divergent payload fails closed.
  The same preflight applies to every `.snupkg` at nuget.org's HTTPS symbol
  package endpoint. The workflow submits only absent symbol coordinates,
  without duplicate acceptance, then downloads and semantically compares every
  remote symbol package (including its portable-PDB payload) before proceeding.
  An unavailable or divergent symbol coordinate fails closed. After publication
  it also downloads and compares every public primary package with the
  build-once payload, then
  clean-installs the `Honua.Sdk` umbrella, representative `Honua.Sdk.Admin` /
  `Honua.Sdk.Grpc` leaves, and the `Honua.Sdk.Cli` tool using a NuGet.config that
  contains only nuget.org. GitHub Packages publication happens only after that
  public-feed proof.
- Prerelease versions publish to GitHub Packages only.
- Dry runs build, inspect, and install the local packages without pushing to
  either feed. They never invoke Trusted Publishing and keep immutable primary
  and symbol packages as workflow artifacts. The `run_staging` input can add
  staging to a dry run; staging is mandatory for every non-dry tag publish.

The workflow uses the Trusted Publishing exchange's short-lived key for
nuget.org and the job-scoped `GITHUB_TOKEN` for GitHub Packages. Build and
package-install validation restore the stable `Geospatial.Grpc` dependency
from nuget.org; the GitHub Packages credential is reserved for the secondary
SDK publication target. Packages are not author-signed: nuget.org
repository-signs every package on ingestion, while modern CA-issued
code-signing certificates are HSM-bound and cannot be stored as base64 GitHub
secrets. Both registries receive the same immutable build-once package payload.

Every build-once primary and symbol archive is covered by a committed-run
`SHA256SUMS`. The publish job rechecks those hashes after artifact download and
uploads machine-readable preflight and post-publication receipts. NuGet's
repository signature can change raw archive bytes; the public comparison hashes
the package payload while excluding only NuGet signature/container plumbing.
Do not use a new workflow dispatch to recover a partially completed release.
Use GitHub's rerun mechanism for the same run so it reuses the immutable tag and
coordinate audit. Registry evidence uploads use an `always()` boundary so a
failed or partial publish retains the preflight/proof files that were produced.
Both failed-job and full-run retries are supported.

## Local Checks

Resolve the package version:

```bash
dotnet msbuild src/Honua.Sdk.Admin/Honua.Sdk.Admin.csproj -nologo -getProperty:PackageVersion
```

For emergency manual releases, update `HonuaSdkVersion` in
`Directory.Build.props` and create a matching `dotnet-sdk-v<PackageVersion>`
tag.

Pack all packages locally:

```bash
mkdir -p ./nupkgs
for project in \
  src/Honua.Sdk.Abstractions/Honua.Sdk.Abstractions.csproj \
  src/Honua.Sdk.Admin/Honua.Sdk.Admin.csproj \
  src/Honua.Sdk.Processes/Honua.Sdk.Processes.csproj \
  src/Honua.Sdk.Geometry/Honua.Sdk.Geometry.csproj \
  src/Honua.Sdk.Spec/Honua.Sdk.Spec.csproj \
  src/Honua.Sdk.Grpc/Honua.Sdk.Grpc.csproj \
  src/Honua.Sdk.GeoServices/Honua.Sdk.GeoServices.csproj \
  src/Honua.Sdk.Scenes/Honua.Sdk.Scenes.csproj \
  src/Honua.Sdk.Field/Honua.Sdk.Field.csproj \
  src/Honua.Sdk.OgcFeatures/Honua.Sdk.OgcFeatures.csproj \
  src/Honua.Sdk.Catalogs/Honua.Sdk.Catalogs.csproj \
  src/Honua.Sdk.Offline/Honua.Sdk.Offline.csproj \
  src/Honua.Sdk.ConsoleShare/Honua.Sdk.ConsoleShare.csproj \
  src/Honua.Sdk.Coverages/Honua.Sdk.Coverages.csproj \
  src/Honua.Sdk.Arrow/Honua.Sdk.Arrow.csproj \
  src/Honua.Sdk.Cog/Honua.Sdk.Cog.csproj \
  src/Honua.Sdk.AI/Honua.Sdk.AI.csproj \
  src/Honua.Sdk.Cli/Honua.Sdk.Cli.csproj \
  src/Honua.Sdk/Honua.Sdk.csproj
do
  dotnet pack "$project" --configuration Release -o ./nupkgs
done
```

## Release declarations

Read this before bumping a contract or schema version, or before adding or removing a
dependency on a honua-server capability.

### Release version declaration

`release/component-versions.json` declares the contract and schema versions this repository serves. The honua-release nightly resolver reads that file at the published source commit and refuses the component when it is missing or invalid, so any contract or schema version bump must change the declaration in the same pull request. The declaration takes effect only after a release-please publication contains it.

### SDK capability baseline

`release/sdk-capability-baseline.json` (`honua.sdk-capability-baseline/v1`, defined by honua-release `schemas/sdk-capability-baseline.v1.schema.json` and `docs/SDK-SERVER-BASELINE-RULE.md`) declares the honua-server capabilities this repository requires and the `minimumServerVersion` derived from them. The honua-release nightly resolver reads it at the source revision of every published NuGet package, and refuses the component when it is missing, invalid, or when those revisions declare different `minimumServerVersion` values. It takes effect only after a release-please publication contains it. Every required capability must be a key in honua-server `docs/gis/data/capability-keys.v1.json`, and `capabilities` must hold exactly one introduction entry per required capability. Add or remove a required capability in the same PR that starts or stops depending on it.
