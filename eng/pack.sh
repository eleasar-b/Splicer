#!/usr/bin/env bash
# Packs EByte.Splicer.Abstractions, EByte.Splicer, EByte.Splicer.Sdk and the ASP.NET Core packages
# EByte.Splicer.AspNetCore.Abstractions and EByte.Splicer.AspNetCore into artifacts/packages and
# writes the package version to artifacts/packages/version.txt. Needs the .NET 11 SDK for the
# default frameworks.
#
# Usage: eng/pack.sh                    version from src/Directory.Build.props (VersionPrefix)
#        eng/pack.sh --suffix ci.42     prerelease, e.g. 0.1.0-ci.42
#        eng/pack.sh --version 0.2.0    exact version, e.g. from a release tag
# Environment: SPLICER_PACK_TFMS (default "net10.0;net11.0")
set -euo pipefail
cd "$(dirname "$0")/.."

args=()
case "${1:-}" in
  --suffix) args+=("-p:VersionSuffix=${2:?suffix required}") ;;
  --version) args+=("-p:Version=${2:?version required}") ;;
  "") ;;
  *) echo "Unknown option: $1" >&2; exit 2 ;;
esac
# Passed as an environment variable: MSBuild splits -p: values at ';' and ','
export SplicerTargetFrameworks="${SPLICER_PACK_TFMS:-net10.0;net11.0}"

rm -rf artifacts/packages
for project in Splicer.Abstractions Splicer Splicer.Sdk Splicer.AspNetCore.Abstractions Splicer.AspNetCore; do
  dotnet pack "src/$project/$project.csproj" -c Release -o artifacts/packages ${args[@]+"${args[@]}"}
done

version="$(dotnet msbuild src/Splicer/Splicer.csproj -getProperty:PackageVersion ${args[@]+"${args[@]}"})"
echo "$version" > artifacts/packages/version.txt
echo "Packed version $version"
