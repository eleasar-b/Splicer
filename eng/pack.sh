#!/usr/bin/env bash
# Packs EByte.Splicer.Abstractions, EByte.Splicer, EByte.Splicer.Sdk, EByte.Splicer.AspNetCore.Abstractions and EByte.Splicer.AspNetCore
# into artifacts/packages and writes the package version to artifacts/packages/version.txt.
#
# Usage: eng/pack.sh                    version from src/Directory.Build.props (VersionPrefix)
#        eng/pack.sh --suffix ci.42     prerelease, e.g. 0.2.0-ci.42
#        eng/pack.sh --version 0.2.0    exact version, e.g. from a release tag
set -euo pipefail
cd "$(dirname "$0")/.."

args=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --suffix) args+=("-p:VersionSuffix=${2:?suffix required}"); shift 2 ;;
    --version) args+=("-p:Version=${2:?version required}"); shift 2 ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
done

rm -rf artifacts/packages
for project in EByte.Splicer.Abstractions EByte.Splicer EByte.Splicer.Sdk EByte.Splicer.AspNetCore.Abstractions EByte.Splicer.AspNetCore; do
  dotnet pack "src/$project/$project.csproj" -c Release -o artifacts/packages ${args[@]+"${args[@]}"}
done

version="$(dotnet msbuild src/EByte.Splicer/EByte.Splicer.csproj -getProperty:PackageVersion ${args[@]+"${args[@]}"})"
echo "$version" > artifacts/packages/version.txt
echo "Packed version $version"
