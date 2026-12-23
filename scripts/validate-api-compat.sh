#!/usr/bin/env bash
# Compares the public API of every shipped library package with the last stable release and
# fails on breaking changes that this change introduces without declaring them.
#
# usage: validate-api-compat.sh [BASE_REF]
#   BASE_REF  commit whose breaking changes are already accepted (default: origin/trunk)
#
# HONUA_API_COMPAT_DECLARATION is the pull request title. Without it, the messages of the
# commits since BASE_REF declare the change.
set -euo pipefail
shopt -s inherit_errexit

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONFIGURATION="${CONFIGURATION:-Release}"
PACKAGE_MANIFEST="eng/shipped-packages.txt"
REPORT_DIR="${ROOT}/artifacts/api-compat"
BREAKING_MARK='^([a-z]+(\([^)]*\))?!: |BREAKING[ -]CHANGE: )'

fail() {
  echo "::error::$1" >&2
  exit "${2:-1}"
}

require_commit() {
  git -C "${ROOT}" rev-parse --verify --quiet "$1^{commit}" \
    || fail "API compatibility ref '$1' was not found. Fetch the full history and its tags."
}

shipped_project() {
  awk -F'|' -v id="$2" '!/^[[:space:]]*(#|$)/ && $2 == id { print $1 }' "$1/${PACKAGE_MANIFEST}"
}

shipped_package_ids() {
  awk -F'|' '!/^[[:space:]]*(#|$)/ { print $2 }' "$1/${PACKAGE_MANIFEST}"
}

is_tool() {
  grep -Fq '<PackAsTool>true</PackAsTool>' "$1"
}

# Baselines are immutable: an advisory published later cannot be patched there, so audit is off.
# They are packed for net11.0; one that targeted an older framework keeps the package references
# that net11.0 would prune.
baseline_pack_args() {
  printf '%s\n' /p:NuGetAudit=false /p:TargetFramework=net11.0 /p:TargetFrameworks=net11.0
  if ! grep -Eq '<TargetFrameworks?>net11\.0</TargetFrameworks?>' "$1"; then
    echo /p:RestoreEnablePackagePruning=false
  fi
}

# Prints the path of the package built from CHECKOUT.
pack() {
  local checkout="$1" project="$2" output="$3"
  local pack_args=(/p:TreatWarningsAsErrors=true /p:ContinuousIntegrationBuild=true)
  if [[ "${checkout}" != "${ROOT}" ]]; then
    mapfile -t -O "${#pack_args[@]}" pack_args < <(baseline_pack_args "${checkout}/${project}")
  fi

  mkdir -p "${output}"
  dotnet pack "${checkout}/${project}" --configuration "${CONFIGURATION}" -o "${output}" "${pack_args[@]}" >&2
  local package
  package="$(find "${output}" -maxdepth 1 -type f -name '*.nupkg' ! -name '*.symbols.nupkg')"
  [[ -f "${package}" ]] || fail "Expected one package from ${project}."
  echo "${package}"
}

# Prints the sorted breaking changes between two packages.
compare() {
  local baseline_package="$1" package="$2"
  local log="${TEMP_DIR}/comparison.log" status=0
  (cd "${ROOT}" && dotnet tool run apicompat -- package "${package}" \
    --baseline-package "${baseline_package}" \
    --run-api-compat \
    --enable-rule-cannot-change-parameter-name) >"${log}" 2>&1 || status=$?
  if grep -qE '(CP|PKV)[0-9]+: ' "${log}"; then
    grep -oE '(CP|PKV)[0-9]+: .*' "${log}" | sort -u
  elif [[ ${status} -ne 0 ]]; then
    cat "${log}" >&2
    fail "The API comparison tool failed without reporting a difference." "${status}"
  fi
}

major_version() {
  sed -nE 's:.*<HonuaSdkVersion>([0-9]+)\..*:\1:p' "$1/Directory.Build.props"
}

is_release_commit() {
  [[ -n "$(git -C "${ROOT}" tag --points-at HEAD --list 'dotnet-sdk-v*')" ]]
}

is_declared() {
  if is_release_commit; then
    (( $(major_version "${ROOT}") > $(major_version "${RELEASE_WORKTREE}") ))
  elif [[ -n "${HONUA_API_COMPAT_DECLARATION:-}" ]]; then
    grep -Eq "${BREAKING_MARK}" <<<"${HONUA_API_COMPAT_DECLARATION}"
  else
    git -C "${ROOT}" log --format=%B "${BASE_COMMIT}..HEAD" | grep -E "${BREAKING_MARK}" >/dev/null
  fi
}

if [[ -e "${ROOT}/eng/api-compat" ]]; then
  fail "eng/api-compat holds API suppressions. Remove it and declare the breaking change instead."
fi

RELEASE_REF="$(git -C "${ROOT}" describe --tags --abbrev=0 \
  --match 'dotnet-sdk-v*' --exclude 'dotnet-sdk-v*-*' 'HEAD^')" \
  || fail "No stable dotnet-sdk-v* release tag was found. Fetch the full history and its tags."
RELEASE_COMMIT="$(require_commit "${RELEASE_REF}")"
if is_release_commit; then
  BASE_COMMIT="${RELEASE_COMMIT}"
else
  BASE_COMMIT="$(require_commit "${1:-${HONUA_API_COMPAT_BASE_REF:-origin/trunk}}")"
fi

TEMP_DIR="$(mktemp -d)"
RELEASE_WORKTREE="${TEMP_DIR}/release"
BASE_WORKTREE="${TEMP_DIR}/base"
cleanup() {
  for worktree in "${RELEASE_WORKTREE}" "${BASE_WORKTREE}"; do
    git -C "${ROOT}" worktree remove --force "${worktree}" >/dev/null 2>&1 || true
  done
  rm -rf "${TEMP_DIR}"
}
trap cleanup EXIT

git -C "${ROOT}" worktree add --detach "${RELEASE_WORKTREE}" "${RELEASE_COMMIT}" >/dev/null
git -C "${ROOT}" worktree add --detach "${BASE_WORKTREE}" "${BASE_COMMIT}" >/dev/null
# The candidate SDK may not have the workloads that an older checkout pins.
cp "${ROOT}/global.json" "${RELEASE_WORKTREE}/global.json"
cp "${ROOT}/global.json" "${BASE_WORKTREE}/global.json"
dotnet tool restore --tool-manifest "${ROOT}/.config/dotnet-tools.json" >/dev/null

rm -rf "${REPORT_DIR}"
mkdir -p "${REPORT_DIR}"
REPORT="${REPORT_DIR}/differences.md"
echo "# Breaking API changes since ${RELEASE_REF}" >"${REPORT}"
introduces_breaks=false

report_section() {
  local title="$1" differences="$2"
  [[ -s "${differences}" ]] || return 0
  printf '\n### %s\n\n' "${title}" >>"${REPORT}"
  sed 's/^/- /' "${differences}" >>"${REPORT}"
}

report_package() {
  local package_id="$1" differences="$2" accepted="$3"
  local introduced="${TEMP_DIR}/introduced" retained="${TEMP_DIR}/retained"
  comm -23 "${differences}" "${accepted}" >"${introduced}"
  comm -12 "${differences}" "${accepted}" >"${retained}"
  printf '\n## %s\n' "${package_id}" >>"${REPORT}"
  report_section "Introduced by this change" "${introduced}"
  report_section "Accepted earlier" "${retained}"
  if [[ -s "${introduced}" ]]; then
    echo "${package_id} has breaking changes that this change introduces:"
    cat "${introduced}"
    introduces_breaks=true
  fi
}

# Prints the breaking changes in CHECKOUT's package since the released one.
find_differences() {
  local checkout="$1" package_id="$2" released_package="$3"
  local project package
  project="$(shipped_project "${checkout}" "${package_id}")"
  if [[ -z "${project}" ]]; then
    echo "Package ${package_id} is no longer shipped."
    return
  fi

  package="$(pack "${checkout}" "${project}" "${TEMP_DIR}/packages/$(basename "${checkout}")/${package_id}")"
  compare "${released_package}" "${package}"
}

mapfile -t package_ids < <(shipped_package_ids "${RELEASE_WORKTREE}")
[[ ${#package_ids[@]} -gt 0 ]] || fail "${RELEASE_REF} declares no packages in ${PACKAGE_MANIFEST}."
[[ -n "$(shipped_package_ids "${ROOT}")" ]] || fail "${PACKAGE_MANIFEST} declares no packages."

for package_id in "${package_ids[@]}"; do
  released_project="$(shipped_project "${RELEASE_WORKTREE}" "${package_id}")"
  if is_tool "${RELEASE_WORKTREE}/${released_project}"; then
    echo "::notice::Skipping ${package_id}: a tool package has no library API."
    continue
  fi

  echo "Comparing ${package_id} with ${RELEASE_REF}..."
  released_package="$(pack "${RELEASE_WORKTREE}" "${released_project}" "${TEMP_DIR}/packages/release/${package_id}")"
  differences="${TEMP_DIR}/differences"
  accepted="${TEMP_DIR}/accepted"
  find_differences "${ROOT}" "${package_id}" "${released_package}" >"${differences}"
  [[ -s "${differences}" ]] || continue

  : >"${accepted}"
  if [[ "${BASE_COMMIT}" != "${RELEASE_COMMIT}" ]]; then
    find_differences "${BASE_WORKTREE}" "${package_id}" "${released_package}" >"${accepted}"
  fi
  report_package "${package_id}" "${differences}" "${accepted}"
done

if [[ -n "${GITHUB_STEP_SUMMARY:-}" ]]; then
  cat "${REPORT}" >>"${GITHUB_STEP_SUMMARY}"
fi

if [[ "${introduces_breaks}" == false ]]; then
  echo "No new breaking API changes since ${RELEASE_REF}."
elif is_declared; then
  echo "::notice::The breaking API changes are declared. See artifacts/api-compat/differences.md."
else
  fail "Undeclared breaking API changes. Undo them, or mark the pull request title and commit as breaking (for example 'fix!: ...')."
fi
