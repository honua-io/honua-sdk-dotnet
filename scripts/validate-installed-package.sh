#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
candidates="${1:?Pass the candidate NuGet package directory}"
shift
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

mkdir "$work/feed"
find "$candidates" -name 'Honua.Sdk*.nupkg' ! -name '*.symbols.nupkg' -exec cp {} "$work/feed/" \;
packages=("$work/feed"/Honua.Sdk.[0-9]*.nupkg)
if [[ ${#packages[@]} != 1 || ! -f "${packages[0]}" ]]; then
  echo "::error::Expected one candidate Honua.Sdk package."
  exit 1
fi
version="${packages[0]##*/Honua.Sdk.}"
version="${version%.nupkg}"

cp "$root/scripts/nuget-smoke/Program.cs" "$work/"
cat > "$work/Smoke.csproj" <<PROJECT
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net11.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Honua.Sdk" Version="[$version]" />
  </ItemGroup>
</Project>
PROJECT
cat > "$work/NuGet.config" <<'CONFIG'
<configuration>
  <packageSources>
    <clear />
    <add key="candidate" value="feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="candidate">
      <package pattern="Honua.Sdk" />
      <package pattern="Honua.Sdk.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
CONFIG

export NUGET_PACKAGES="$work/packages"
dotnet restore "$work/Smoke.csproj" --configfile "$work/NuGet.config"
dotnet run --project "$work/Smoke.csproj" --no-restore --configuration Release -- "$@"
