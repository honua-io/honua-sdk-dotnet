#!/usr/bin/env bash
# Run one test project, and fail when a test fails or none is executed.
# Usage: scripts/run-tests.sh <project> [dotnet test arguments]
set -euo pipefail

results="$(mktemp -d)"
trap 'rm -rf "${results}"' EXIT

dotnet test "$@" --logger "trx;LogFileName=results.trx" --results-directory "${results}"
python3 "$(dirname "$0")/check-executed-tests.py" --minimum 1 "${results}/results.trx"
