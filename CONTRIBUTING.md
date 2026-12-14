# Contributing to Splicer

Thanks for your interest. This page explains how to build and test Splicer and where things live.
The binding coding rules are in [CLAUDE.md](CLAUDE.md); they apply to humans and AI agents alike.

## Build and test

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet test                                                          # all tests
eng/pack.sh --suffix dev                                             # NuGet packages into artifacts/packages
tests/PackageSmoke/run.sh "$(cat artifacts/packages/version.txt)"   # end-to-end test of the packages
```

The samples use the plug-in SDK's build logic straight from `src/EByte.Splicer.Sdk/Sdk`, so a
change there is covered by `dotnet test`.

## Repository layout

| Path | Contents |
|---|---|
| `src/EByte.Splicer.Abstractions` | `IPlugin`, `PluginInfo`, `IExtensions<T>`, `[SplicerContract]`, `[SplicerPlugin]` (shared with the host) |
| `src/EByte.Splicer` | `PluginHost`, `PluginWatcher`, `AddSplicer` and the other public types; internals in `Metadata/`, `Loading/`, `Lifecycle/`, `Extensions/`, `Services/` and `Watching/`; leak diagnostics in `Diagnostics/` (`EByte.Splicer.Diagnostics`) |
| `src/EByte.Splicer.Sdk` | The MSBuild project SDK `EByte.Splicer.Sdk` (props/targets only, no assembly) |
| `src/EByte.Splicer.AspNetCore.Abstractions` | `[SplicerWebPlugin]`, the web frontend of a plug-in |
| `src/EByte.Splicer.AspNetCore` | Plug-in controllers and static files for ASP.NET Core: application parts added and removed at run time (`Controllers/`), route prefix per plug-in, per-request scopes and drain on unload (`Requests/`), cache cleanup (`Caches/`), static files (`StaticFiles/`) |
| `samples/` | Sample host contracts, plug-ins and a web host; see the [samples table](README.md#samples) |
| `tests/EByte.Splicer.Tests` | Tests for loading, plug-in references and unloading |
| `tests/EByte.Splicer.AspNetCore.Tests` | Integration tests for plug-in controllers on a test server |
| `tests/PackageSmoke` | End-to-end test of the packed NuGet packages: plug-ins built with the SDK, loaded and unloaded by a host |
| `eng/pack.sh` | Packs all five packages into `artifacts/packages` |
| `.github/workflows` | `ci.yml` (tests on Linux and Windows with .NET 11, packs, smoke-tests), `publish.yml` (release to nuget.org on a `v*` tag, see [docs/releasing.md](docs/releasing.md)) |

## Namespaces

Every namespace starts with `EByte` and mirrors the folders: the project folder is the root
namespace (`src/EByte.Splicer`), each subfolder adds a segment (`src/EByte.Splicer/Loading` is
`EByte.Splicer.Loading`). The `*.Abstractions` packages share the namespace of the package they
belong to (`EByte.Splicer`, `EByte.Splicer.AspNetCore`). Samples are
`EByte.Splicer.Samples.<folder>`. The build checks this (IDE0130).

## Changes and releases

- Every user-visible change gets an entry in [CHANGELOG.md](CHANGELOG.md), breaking changes in
  their own section.
- When you change the README, follow the [README guidelines](docs/readme-guidelines.md).
- Releases are described in [docs/releasing.md](docs/releasing.md).
