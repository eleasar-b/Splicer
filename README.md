# Splicer

[![CI](https://github.com/eleasar-b/splicer/actions/workflows/ci.yml/badge.svg)](https://github.com/eleasar-b/splicer/actions/workflows/ci.yml)

A plug-in framework for modern .NET. Plug-ins are loaded at run time into their own collectible
`AssemblyLoadContext`s and can be **fully unloaded**, assemblies included. Plug-ins can use each
other directly through interfaces, without RPC.

> Status: early development (0.x), published on nuget.org. Breaking changes are possible between minor versions; see the [changelog](CHANGELOG.md). The packages target .NET 11.

## Getting started

| Package | For | Contents |
|---|---|---|
| `EByte.Splicer` | hosts | `PluginHost`, `AddSplicer`, `PluginWatcher`, leak diagnostics |
| `EByte.Splicer.Abstractions` | hosts and plug-ins | `IPlugin`, `IExtensions<T>`, attributes (comes with both of the others) |
| `EByte.Splicer.Sdk` | plug-in projects | MSBuild project SDK that removes the plug-in boilerplate |
| `EByte.Splicer.AspNetCore` | ASP.NET Core hosts | `AddPluginControllers`, `MapPluginControllers`, `MapPluginStaticFiles`: plug-ins add MVC controllers and web frontends |
| `EByte.Splicer.AspNetCore.Abstractions` | web plug-ins | `[assembly: SplicerWebPlugin]`: a plug-in's frontend entry and icon ([docs](docs/aspnetcore.md)) |

The host references the library:

```sh
dotnet add package EByte.Splicer
```

A plug-in project uses the SDK. It references `EByte.Splicer.Abstractions` at compile time only,
keeps assemblies that the host provides out of the plug-in folder and can copy the plug-in into
the host's plug-in directory after each build:

```xml
<Project Sdk="EByte.Splicer.Sdk/0.6.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <SplicerDeployDirectory>../MyApp/bin/Debug/net11.0/plugins</SplicerDeployDirectory>
  </PropertyGroup>
  <ItemGroup>
    <!-- Provided at run time by the host or by another plug-in: compile against it, do not copy -->
    <ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" SplicerShared="true" />
  </ItemGroup>
</Project>
```

A contract assembly sets `<SplicerProjectKind>Contract</SplicerProjectKind>`. All options:
[docs/plugin-sdk.md](docs/plugin-sdk.md).

## Concept

- Each plug-in lives in its own folder. **No configuration file**: Splicer reads everything it
  needs from the assemblies' metadata, without loading them.
  - The main assembly is `<FolderName>.dll` (or the only DLL with a public `IPlugin` class).
  - Every plug-in identifies itself with an assembly attribute:
    ```csharp
    [assembly: SplicerPlugin("3f6c1a2e-8d4b-4f0a-9c3e-5b7d2e1f0a9c", "EByte.Postgres",
        DisplayName = "PostgreSQL")]
    ```
    The **id** (a GUID) is the plug-in's identity and never changes; attach persisted data,
    permissions and licenses to it. The **key** is its address and namespace: you unload and
    reload a plug-in by key, and the ASP.NET Core integration puts its routes and files below it.
    A plug-in may change its key in a later version, and a different plug-in that reuses a known
    key is recognized by its id. Keys are dot-separated segments of ASCII letters and digits, each
    starting with a letter (at most 64 characters), compared case-insensitively. Loading a plug-in
    whose id or key is already in use fails. `DisplayName`, `Version` (default: the assembly's
    informational version) are optional; all of it is on `PluginDescriptor`. Web plug-ins
    describe their frontend with a separate attribute of the ASP.NET Core integration
    (`[assembly: SplicerWebPlugin]`, see [docs/aspnetcore.md](docs/aspnetcore.md)); the core knows
    nothing about the web. A contract package needs no attribute: its key is its folder name.
- **Shared assemblies** (`EByte.Splicer.Abstractions`, Microsoft DI and any the host names) come from
  the default context.
- **Contracts:** an assembly with interfaces for other plug-ins is marked with
  `[assembly: SplicerContract]`. The plug-in that ships it in its folder exports it.
- **Dependencies are inferred:** a plug-in that references a contract assembly (with
  `SplicerShared="true"`, so it does not ship a copy) depends on the plug-in that exports it. It gets
  exactly that assembly instance, so the interface types are identical and calls are plain .NET
  calls. Two plug-ins shipping the same contract are rejected. Dependencies are matched by contract
  assembly, never by id or key, so a plug-in that changes its key does not break its dependents.
- **Contract versions are checked on load:** a plug-in built against `Contracts 1.3` loads if the
  exporter provides `1.3` or a later `1.x`; a different major version or a lower version is
  rejected with a clear error instead of a `MissingMethodException` later.
- **Contract packages:** a folder that only contains contract assemblies (no `IPlugin`) is a
  package of its own. Use it for extension points that several plug-ins implement; unloading the
  package unloads all implementers first.
- **Dependency injection:** Splicer uses Microsoft.Extensions.DependencyInjection. Each plug-in
  registers its services in `IPlugin.ConfigureServices(IServiceCollection)` and gets its **own
  container**, which is disposed when the plug-in is unloaded. A plug-in's constructors can inject:
  - host services whose type lives in a shared assembly, or that the host exposes with
    `options.ExposeHostService<T>()`,
  - services of the plug-ins it depends on, if the service type lives in one of their contracts,
  - its own services and `PluginInfo`.

  Singletons are passed on as instances, so unloading a plug-in never disposes a singleton that
  belongs to the host or to a dependency. Open generic host services such as `ILogger<T>` are
  supported when the host registers them by implementation type. Not supported yet: keyed and
  scoped host services.
- **Host setup:**
  ```csharp
  services.AddLogging();
  services.AddSplicer(o => o
      .ExposeHostService<ILoggerFactory>()
      .ExposeHostService(typeof(ILogger<>))
      .SharedAssemblies.Add("MyApp.Contracts"));

  var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
  pluginHost.PluginLoaded += (_, e) => Console.WriteLine($"Loaded {e.Plugin.Key}");
  pluginHost.LoadAll("plugins");
  var commands = pluginHost.GetServices<ICommand>();
  ```
- **Load phases:** `pluginHost.LoadAll(root, filter)` loads only the plug-ins the filter accepts, so a
  host can load its infrastructure plug-ins first, do its own work, and then load the rest. The filter
  sees each folder's `PluginDescriptor` before anything is loaded, including the plug-in's assembly
  attributes, so a host can read its own marker attribute and decide which plug-ins it trusts to go
  first. Rejected folders are skipped without an error, already loaded folders are always skipped,
  and folders that cannot be read are only reported by a call without a filter. A plug-in that
  depends on a rejected plug-in that is not loaded yet fails as a missing dependency, so the filter
  must also accept the contract packages the accepted plug-ins need.
  ```csharp
  pluginHost.LoadAll("plugins", d => d.AssemblyAttributes.Any(a => a.TypeName == "MyApp.InfrastructureAttribute")
                                     && trustedIds.Contains(d.Id));
  LoadSettings();               // the host's own step between the phases
  pluginHost.LoadAll("plugins"); // everything else
  ```
- **Lifecycle:** `IPlugin.ConfigureServices` → `OnStarted` → … → `OnStopping` → container disposed
  → load context unloaded. The host raises `PluginLoaded`, `PluginUnloading` and `PluginUnloaded`.
- **Cascading unload:** `pluginHost.Unload("Greeter")` first stops and unloads every plug-in that depends
  on it. `unloadResult.WaitForCollection()` checks that the assemblies are really gone from memory, and
  `unloadResult.StillAlive` names the ones that are still being held.
- DLLs are loaded from a stream, so the files are not locked.
- **Extension points:** a plug-in that wants *all* implementations of an interface (e.g. every
  `IFormatter`) injects `IExtensions<IFormatter>`. `GetAll()` returns the current implementations
  of all loaded plug-ins, without a dependency on each implementer. `Changed` reports `Added` after
  an implementer was loaded and `Removed` before one is unloaded. Do not store the instances;
  call `GetAll()` again. Handlers are removed automatically when the subscribing plug-in is
  unloaded. The host gets the same view with `pluginHost.GetExtensions<T>()`.
  ```csharp
  internal sealed class FormatterPipeline(IExtensions<IFormatter> formatters) : IPipeline
  {
      public string Run(string input) => formatters.GetAll().Aggregate(input, (text, f) => f.Format(text));
  }
  ```
- **Leak diagnostics:** if `WaitForCollection()` returns false, `unloadResult.DiagnoseLeaks()` explains
  why. It searches shared static fields, process-wide events, timers, the thread pool, host
  services and the plug-ins that are still loaded for references into the unloaded plug-in and
  reports each chain with its kind (`EventHandler`, `Timer`, `ThreadPoolWorkItem`, `StaticField`,
  `HostService`, `OtherPlugin`, `Meter`, `TelemetryListener`) and a path, for example:
  ```
  Plug-in 'Leaky' is still in memory: The event EByte.Splicer.Samples.HostContracts.HostEvents.Tick still has the
  handler Leaky.LeakyPlugin.OnTick. Remove it in IPlugin.OnStopping.
  ```
  A thread that is still running plug-in code cannot be seen from inside the process; the report
  then says so and points to `dotnet-dump gcroot`.
- **Telemetry:** the runtime keeps every `Meter`, `ActivityListener`, `MeterListener` and
  `DiagnosticListener` subscription in a process-wide list until it is disposed. A meter whose
  observable instrument calls plug-in code therefore keeps the plug-in in memory; EF Core creates
  such a meter and never disposes it. Splicer disposes these meters when it unloads the plug-in
  (after `OnStopping` and the plug-in's container), unless `SplicerOptions.DisposePluginMeters` is
  false. A meter counts as the plug-in's only if an instrument callback is plug-in code and no
  callback is code of the host or another plug-in, so host meters with the same name stay. .NET has
  no public API for an instrument's callback; Splicer reads it from a private field, and if a .NET
  version moves it, no meter is disposed and a warning is traced. Listeners and subscriptions with
  plug-in callbacks are not disposed automatically: dispose them in `OnStopping`. `DiagnoseLeaks()`
  reports all of these as `Meter` or `TelemetryListener`. An `ActivitySource` or `DiagnosticListener`
  the plug-in forgets to dispose does not hold it, because they keep no plug-in code.
- **Hot reload:** `pluginHost.Reload("Greeter")` reloads a plug-in and its dependents from their folders.
  The new files are read and checked first, so a broken or incompatible DLL leaves the running
  version in place. If the new version fails while it starts (`OnStarted` throws), the old one is
  already unloaded; the `PluginException` carries its `UnloadResult` in `Unloaded`.
  `new PluginWatcher(host, "plugins")` does this automatically: a replaced DLL reloads its plug-in,
  a new folder is loaded, a removed folder is unloaded. Events: `Reloaded`, `ReloadFailed`.

## ASP.NET Core

Plug-ins can extend a running web API with ordinary attribute-routed controllers
(`[ApiController]`, `[Route("todos")]`, `ControllerBase`) and ship a web frontend in `wwwroot`;
the host adds them with three lines:

```csharp
webApplicationBuilder.Services.AddSplicer().AddPluginControllers();
// ...
webApplication.MapPluginControllers();   // /api/{key}/todos
webApplication.MapPluginStaticFiles();   // /apps/{key}/index.js
```

Each plug-in's routes and files live below its key in lower case (`/api/ebyte.postgres/...`), so
plug-ins cannot collide with each other or with the host. The controllers' actions appear when the plug-in is loaded. Each request runs in a scope of the plug-in's own
container, with host services as a fallback. Unloading removes the actions (new requests get
404), waits for in-flight requests and clears the framework caches that would otherwise keep the
plug-in in memory. Details: [docs/aspnetcore.md](docs/aspnetcore.md). Try it with
`dotnet run --project samples/WebHost`.

## Security

`AssemblyLoadContext` isolates dependencies but is **not a security sandbox**. Plug-ins run with
full trust inside the host process. Only load plug-ins you trust.

## Layout

| Path | Contents |
|---|---|
| `src/EByte.Splicer.Abstractions` | `IPlugin`, `PluginInfo`, `IExtensions<T>`, `[SplicerContract]`, `[SplicerPlugin]` (shared with the host) |
| `src/EByte.Splicer` | `PluginHost`, `PluginWatcher`, `AddSplicer` and the other public types; internals in `Metadata/`, `Loading/`, `Lifecycle/`, `Extensions/`, `Services/` and `Watching/`; leak diagnostics in `Diagnostics/` (`EByte.Splicer.Diagnostics`) |
| `src/EByte.Splicer.Sdk` | The MSBuild project SDK `EByte.Splicer.Sdk` (props/targets only, no assembly) |
| `src/EByte.Splicer.AspNetCore.Abstractions` | `[SplicerWebPlugin]`, the web frontend of a plug-in |
| `src/EByte.Splicer.AspNetCore` | Plug-in controllers and static files for ASP.NET Core: application parts added and removed at run time (`Controllers/`), route prefix per plug-in, per-request scopes and drain on unload (`Requests/`), cache cleanup (`Caches/`), static files (`StaticFiles/`) |
| `samples/` | Namespaces `EByte.Splicer.Samples.<folder>`. Built with the SDK's build logic from source. `Greeter` (provides `IGreeter`), `Shouter` (uses it), `Formatting` (contract package) with `UpperCase` and `Reverse`, `Pipeline` (uses all formatters via `IExtensions<T>`), `Leaky`, `LeakyTimer`, `LeakyThread`, `LeakyMeter`, `LeakyListener` (intentional leaks), `ShouterV2` (version conflict), `LoudGreeter` (a second `IGreeter` in a dependent), `Faulty` (fails on demand, entry class with a base class), `TodoApi` (controller plug-in with a frontend in `wwwroot`) and `SlowApi` (slow controller) with the web host `WebHost` |
| `tests/EByte.Splicer.Tests` | Tests for loading, plug-in references and unloading |
| `tests/EByte.Splicer.AspNetCore.Tests` | Integration tests for plug-in controllers on a test server |
| `tests/PackageSmoke` | End-to-end test of the packed NuGet packages: plug-ins built with the SDK, loaded and unloaded by a host |
| `eng/pack.sh` | Packs all five packages into `artifacts/packages` |
| `.github/workflows` | `ci.yml` (tests on Linux and Windows with .NET 11, packs, smoke-tests), `publish.yml` (release to nuget.org on a `v*` tag, see [docs/releasing.md](docs/releasing.md)) |

```sh
dotnet test                                      # .NET 11 SDK
eng/pack.sh --suffix dev && tests/PackageSmoke/run.sh "$(cat artifacts/packages/version.txt)"   # packages
```

Every namespace starts with `EByte` and mirrors the folders: the project folder is the root
namespace (`src/EByte.Splicer`), each subfolder adds a segment (`src/EByte.Splicer/Loading` is
`EByte.Splicer.Loading`). The `*.Abstractions` packages share the namespace of the package they
belong to (`EByte.Splicer`, `EByte.Splicer.AspNetCore`). The build checks this (IDE0130).

See [CLAUDE.md](CLAUDE.md) for the coding rules and [CHANGELOG.md](CHANGELOG.md) for the changes
between versions, including breaking ones.

## License

[MIT](LICENSE)
