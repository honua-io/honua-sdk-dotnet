# Certification inputs

`.NET SDK Protocol Certification` (`.github/workflows/sdk-certification.yml`)
installs the published `Honua.Sdk` package and runs the protocol suites against
an attested honua-server image. It runs only when dispatched, and it fails
when a test fails or a mapped test does not run. An operation that is recorded as
a gap does not fail it. The package and the image are pinned in one file,
[`candidate-pins.json`](candidate-pins.json):

| Field | Meaning | Source of truth |
|---|---|---|
| `sdkPackageId` | Always `Honua.Sdk` | — |
| `sdkPackageVersion` | Published package version | nuget.org; `clientArtifacts.honua-sdk-dotnet.version` in the honua-release manifest |
| `sdkPackageRegistry` | Always `nuget.org` | — |
| `sdkPackageSha512` | Base64 SHA-512 of the nupkg | nuget.org catalog `packageHash` |
| `sdkPackageDigest` | `sha256:` of the same nupkg | `clientArtifacts.honua-sdk-dotnet.digest` |
| `sdkSourceSha` | Commit the package was built from | nuget.org catalog `repository.commit`, nuspec, `clientArtifacts.honua-sdk-dotnet.sourceSha` |
| `serverSourceSha` | honua-server commit of the release candidate | the honua-release nightly resolver's selection |
| `serverImageDigest` | Digest of `ghcr.io/honua-io/honua-server:nightly-<sha7>` | GHCR |
| `fixtureRevision` | `sha256:` of honua-server `tests/seed/base-schema.sql` at `serverSourceSha` | honua-server |
| `candidateCut` | UTC cut time of the pinned candidate, emitted as the evidence `candidate_cut_at` | `protocolCertification.candidateCutAt` in the honua-release manifest |

`scripts/prepare-installed-package-certification.py` is the only reader. The
workflow loads the file through `--emit-env`. The restore step installs exactly
`sdkPackageVersion` from nuget.org into a clean consumer, with signature
validation left on. It then fails closed unless the installed nupkg matches
`sdkPackageSha512`, `sdkPackageDigest` and `sdkSourceSha`.

## Nightly-dispatched runs

The honua-release nightly runs this workflow from this repository's trunk (the
harness) against the exact pinned published package (ruling
`sdk-harness-trunk-pinned-package-2026-10-27`). A run with `nightly_dispatch_id`
does not read `candidate-pins.json` and skips `--check`. Its dispatched inputs are
the governed identity, and all of these are required:

- `requirements_ref` and `requirements_revision`
- `sdk_package` (`Honua.Sdk`), `sdk_package_version`, `sdk_package_digest`
  (`sha256:` of the nupkg) and `sdk_source_sha`
- `server_image`, `server_source_sha` and `release_cut` (the candidate cut)

`--dispatched-pins-output` downloads the package from nuget.org and refuses
unless its bytes hash to `sdk_package_digest` and its nuspec records
`sdk_source_sha`. It then writes `artifacts/package/dispatched-pins.json` and
the rest of the run reads that file. `fixtureRevision` there is measured from
the seed at `server_seed_ref` (default `server_source_sha`), not taken from an
input. The pulled image's `org.opencontainers.image.revision` label must equal
`server_source_sha`.

Each executed receipt identity then also carries `harness_commit` (`GITHUB_SHA`),
`client_package` and `client_package_digest`. Its `producer_source_sha` is
`sdk_source_sha`, the published source rather than the harness. Runs without a
dispatch id emit the identity they emitted before.

## Checking the pins

```bash
python3 scripts/prepare-installed-package-certification.py --check
```

`--check` needs `gh` (authenticated or `GH_TOKEN`) and PyYAML. It downloads the
package and verifies the following:

- nuget.org lists the version, its catalog SHA-512 and source commit match the
  pins, and the downloaded bytes match the catalog and both pinned digests.
- The honua-release `platform-manifest.yaml` on `trunk` pins the same package.
  This covers version, digest, source commit, registry and `published` state
  under `clientArtifacts.honua-sdk-dotnet`, plus `components.honua-sdk-dotnet`.
- `serverSourceSha` is the manifest's `components.honua-server.sha` or a newer
  commit on top of it. The manifest keeps a hand snapshot while the nightly
  resolver selects newer trunk candidates. When the two commits are equal, the
  digests must match too.
- `nightly-<sha7>` on GHCR resolves to `serverImageDigest`, and the seed at
  `serverSourceSha` hashes to `fixtureRevision`. When the pin is exactly the
  manifest server snapshot, a rebuilt tag is accepted if GHCR still serves the
  manifest digest. Certification pulls that digest, not the tag.
- When `serverSourceSha` is exactly the manifest server snapshot,
  `candidateCut` equals the manifest `protocolCertification.candidateCutAt`.
  The honua-release protocol gate compares the evidence cut with that value.

Each drift is reported on its own `::error::` line naming the field, the pinned
value and the published value. A certification run executes `--check` before
restoring. The `Certification Pins` job in `ci.yml` executes it for pull requests
that change the pin file, so external drift does not fail unrelated PRs.

## Advancing a pin

1. Read the new values:
   - Package: the catalog entry linked from
     `https://api.nuget.org/v3/registration5-gz-semver2/honua.sdk/<version>.json`
     (`packageHash`, `repository.commit`). For the `sha256:`, run `sha256sum` on the
     downloaded nupkg.
   - Server: the honua-release nightly resolver's selected honua-server commit
     (`RESOLVED honua-server <sha> <image@digest>`).
   - Image: `docker buildx imagetools inspect ghcr.io/honua-io/honua-server:nightly-<sha7>`.
   - Fixture: `gh api "repos/honua-io/honua-server/contents/tests/seed/base-schema.sql?ref=<sha>" -H "Accept: application/vnd.github.raw" | sha256sum`.
   - Cut: `protocolCertification.candidateCutAt` in the honua-release manifest, when the
     server pin is the manifest snapshot. `--follow-manifest` copies it with that snapshot.
2. Edit `certification/candidate-pins.json`. Change only the fields that moved. When the
   server moved, update the table in `conformance/PINS.md` too.
3. Run `--check` until it exits 0, and run
   `python3 -m unittest discover -s scripts/tests -p 'test_*.py'`.
4. Open a pull request. `Certification Pins` runs `--check`. To certify the
   package, dispatch the workflow with `tier=nightly` on the branch:
   `gh workflow run sdk-certification.yml --ref <branch> -f tier=nightly`.

Do not advance the package past what honua-release has adopted in
`clientArtifacts.honua-sdk-dotnet`, because `--check` refuses it. Advance
honua-release first (R25), then this file.

## Following the release manifest

`.github/workflows/certification-pin-follow.yml` runs daily and on
`workflow_dispatch`. It compares this file with
`clientArtifacts.honua-sdk-dotnet` on honua-release `trunk`. When that
published coordinate differs, `--follow-manifest` updates the SDK package
fields. Version, digest, and source commit come from the manifest. The SHA-512
comes from the nuget.org bytes of that version. The workflow then runs
`--check`. A server pin that is behind `components.honua-server` moves up to
that snapshot's commit, image digest, and the seed hash at that commit.
GHCR must serve that digest, either as `nightly-<sha7>` or, after a rebuild of
the same commit moves the tag, as the manifest digest itself. A server pin
ahead of the snapshot stays: the manifest's hand snapshot may lag the nightly
resolver. A diverged server pin is refused and is not rewritten.

An unpublished `publicationState`, or a version that nuget.org does not serve,
fails the run and does not open a pull request. The workflow opens or updates
one pull request, branch `chore/certification-pin-follow` into `trunk`. It
does not merge. It does not certify the package either: that needs a
dispatch. Commits on the branch
use the repository owner identity. A push made with `GITHUB_TOKEN` starts no
checks, and repository settings do not let it create pull requests, so the job
pushes the branch and opens or edits the pull request with the release
automation app token (`BOT_APP_ID`), scoped to contents and pull requests.
