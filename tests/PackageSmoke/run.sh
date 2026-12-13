#!/usr/bin/env bash
# End-to-end test of the NuGet packages: builds two plug-ins with EByte.Splicer.Sdk (one of them
# with an npm frontend build) and a host with EByte.Splicer from artifacts/packages, checks the
# plug-in folders, then loads, uses and unloads the plug-ins.
#
# Usage: tests/PackageSmoke/run.sh <package version>
set -euo pipefail

version="${1:?package version required, e.g. 0.2.0-ci.1}"
cd "$(dirname "$0")"

rm -rf obj/plugins obj/packages ./*/bin ./*/obj Smoke.Greeter/node_modules Smoke.Greeter/package-lock.json Smoke.Greeter/wwwroot/gen.js
# A C# file below node_modules must not be compiled (it would not compile). As node_modules exists,
# the SDK skips npm install.
mkdir -p Smoke.Greeter/node_modules/broken
echo 'this is not C#' > Smoke.Greeter/node_modules/broken/Broken.cs
# The project SDK version comes from global.json, so it matches the packages under test
printf '{\n  "msbuild-sdks": {\n    "EByte.Splicer.Sdk": "%s"\n  }\n}\n' "$version" > global.json

# The plug-ins get the Abstractions version baked into the SDK package; only the host is told the version.
props=(-c Release "-p:SmokePackageVersion=$version")
dotnet build Smoke.Greeter/Smoke.Greeter.csproj "${props[@]}"
dotnet build Smoke.Shouter/Smoke.Shouter.csproj "${props[@]}"
dotnet build Smoke.Host/Smoke.Host.csproj "${props[@]}"

failed=0
expect() { [[ -e "obj/plugins/$1" ]] || { echo "Missing: $1"; failed=1; }; }
reject() { [[ ! -e "obj/plugins/$1" ]] || { echo "Must not be deployed: $1"; failed=1; }; }

expect Smoke.Greeter/Smoke.Greeter.dll
expect Smoke.Greeter/Smoke.Greeter.Contracts.dll
expect Smoke.Greeter/wwwroot/index.js
expect Smoke.Greeter/wwwroot/gen.js
expect Smoke.Shouter/Smoke.Shouter.dll
for plugin in Smoke.Greeter Smoke.Shouter; do
  reject "$plugin/EByte.Splicer.Abstractions.dll"
  reject "$plugin/Microsoft.Extensions.DependencyInjection.Abstractions.dll"
  reject "$plugin/Smoke.HostContracts.dll"
done
reject Smoke.Shouter/Smoke.Greeter.Contracts.dll
reject Smoke.Shouter/Smoke.HostBase.dll
[[ $failed == 0 ]] || { echo "Plug-in folders are wrong:"; ls -R obj/plugins; exit 1; }

dotnet "Smoke.Host/bin/Release/net11.0/Smoke.Host.dll" obj/plugins
