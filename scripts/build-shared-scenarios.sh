#!/usr/bin/env bash
# Builds the shared scenarios and live tests against the source, or against a version published on nuget.org.
set -euo pipefail

package_version="${1:-}"
properties=(/p:TreatWarningsAsErrors=true /p:EnforceCodeStyleInBuild=true)
if [[ -n "${package_version}" ]]; then
  properties+=(
    "/p:HonuaSdkPackageVersion=${package_version}"
    "/p:RestoreConfigFile=${PWD}/conformance/published-package.NuGet.config"
  )
fi
dotnet build tests/Honua.Sdk.SharedScenarios.Tests/Honua.Sdk.SharedScenarios.Tests.csproj \
  --configuration Release "${properties[@]}"
