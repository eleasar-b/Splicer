#!/usr/bin/env bash
# End-to-end test of the NuGet packages: builds two plug-ins with EByte.Splicer.Sdk and a host with
# EByte.Splicer from artifacts/packages, checks the plug-in folders, then loads, uses and unloads
# the plug-ins.
#
# Usage: tests/PackageSmoke/run.sh <package version> [target framework, default net10.0]
set -euo pipefail

version="${1:?package version required, e.g. 0.2.0-ci.1}"
tfm="${2:-net10.0}"
cd "$(dirname "$0")"

rm -rf obj/plugins obj/packages ./*/bin ./*/obj
# The project SDK version comes from global.json, so it matches the packages under test
printf '{\n  "msbuild-sdks": {\n    "EByte.Splicer.Sdk": "%s"\n  }\n}\n' "$version" > global.json

# The plug-ins get the Abstractions version baked into the SDK package; only the host is told the version.
props=(-c Release "-p:SmokePackageVersion=$version" "-p:SmokeTfm=$tfm")
dotnet build Smoke.Greeter/Smoke.Greeter.csproj "${props[@]}"
dotnet build Smoke.Shouter/Smoke.Shouter.csproj "${props[@]}"
dotnet build Smoke.Host/Smoke.Host.csproj "${props[@]}"

failed=0
expect() { [[ -e "obj/plugins/$1" ]] || { echo "Missing: $1"; failed=1; }; }
reject() { [[ ! -e "obj/plugins/$1" ]] || { echo "Must not be deployed: $1"; failed=1; }; }

expect Smoke.Greeter/Smoke.Greeter.dll
expect Smoke.Greeter/Smoke.Greeter.Contracts.dll
expect Smoke.Shouter/Smoke.Shouter.dll
for plugin in Smoke.Greeter Smoke.Shouter; do
  reject "$plugin/Splicer.Abstractions.dll"
  reject "$plugin/Microsoft.Extensions.DependencyInjection.Abstractions.dll"
  reject "$plugin/Smoke.HostContracts.dll"
done
reject Smoke.Shouter/Smoke.Greeter.Contracts.dll
reject Smoke.Shouter/Smoke.HostBase.dll
[[ $failed == 0 ]] || { echo "Plug-in folders are wrong:"; ls -R obj/plugins; exit 1; }

dotnet "Smoke.Host/bin/Release/$tfm/Smoke.Host.dll" obj/plugins
