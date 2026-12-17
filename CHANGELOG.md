# Changelog

## 0.9.0

### New

- `PluginDescriptor.ImplementedInterfaces` lists the interfaces from other assemblies that the main
  assembly's non-abstract classes implement, also through base classes in the main assembly.
- `PluginDescriptor.ServiceDependencies` lists the services the main assembly's public constructors
  take, each with a `ServiceDependencyKind`: `Required` for a plain parameter, `Optional` for a nullable
  one or one with a default value, `Many` for an `IEnumerable<T>`. A service that another public
  constructor of the same class leaves out is `Optional`; across classes the strictest use wins.
- `PluginDescriptor.ContractTypes` lists the public interfaces of the folder's contract assemblies with
  their attributes as `ContractTypeData`.
- All three are read from metadata without loading the plug-in, so a host can tell which services a
  plug-in provides and needs before loading it, for example to check that every needed service has a
  provider. Services are named by `TypeIdentity` (assembly name and full type name); generic interfaces
  and services fetched from an `IServiceProvider` are not seen.

## 0.8.0

### New

- `SplicerOptions.AddPluginService<TService>(factory)` gives every plug-in its own instance of a
  host-made service. The factory gets the host's services and the plug-in's `PluginInfo`, so the
  host can hand out services that know which plug-in uses them, such as a store that keeps each
  plug-in's data apart. Plug-ins inject the service like any other; their container owns and
  disposes the instance when they unload, so the factory returns a new instance per plug-in. It
  replaces host and dependency services of the same type. The service type's assembly is shared
  automatically.

## 0.7.0

### New

- `PluginDescriptor.Description` and `PluginDescriptor.Authors`, read without loading the plug-in
  like `DisplayName` and `Version`. They come from the new optional properties
  `SplicerPluginAttribute.Description` and `SplicerPluginAttribute.Authors` (several authors
  separated by commas, as in NuGet), else from the main assembly's `AssemblyDescriptionAttribute`
  and `AssemblyCompanyAttribute`, so `<Description>` and `<Authors>` (or `<Company>`) in the project
  file are enough. A company equal to the assembly name, which the .NET SDK sets when the project
  sets neither, is ignored. Both are null for contract packages.
- `PluginHost.Inspect(pluginDirectory)` returns a folder's `PluginDescriptor` without loading any
  assembly, and throws `PluginException` if the folder cannot be read.
- `PluginHost.InspectAll(rootDirectory)` inspects every folder that `LoadAll` would look at and
  returns a `PluginInspection` per folder with the folder, the descriptor or the error message.
  Hosts use it to list installed plug-ins, loaded or not, and broken folders.
- `PluginHost.GetDependents(pluginKey)` returns the keys of the loaded plug-ins that `Unload` and
  `Reload` would unload with the plug-in, directly and indirectly, in unload order and without the
  plug-in itself, so a host can ask for confirmation. It throws `PluginException` if the plug-in is
  not loaded.

## 0.6.0

### New

- `PluginHost.LoadAll(rootDirectory, filter)` loads only the plug-ins the filter accepts, so a host
  can load in phases (for example its infrastructure plug-ins first, then the rest). The filter sees
  each folder's `PluginDescriptor` without the plug-in being loaded. Rejected folders are skipped
  without an error; folders that are already loaded are skipped as before; folders that cannot be
  read are only reported by a call without a filter. A plug-in that depends on a rejected plug-in
  that is not loaded yet fails as a missing dependency whose message names the filter.

## 0.5.0

### New

- Splicer disposes a plug-in's meters when it unloads the plug-in: every `Meter` with an observable
  instrument whose callback is plug-in code, and no callback of the host or another plug-in. The
  runtime keeps undisposed meters in a process-wide list, so such a meter (EF Core creates one and
  never disposes it) kept the plug-in in memory. `SplicerOptions.DisposePluginMeters` (default true)
  turns this off. If the step fails, a warning is traced and unloading goes on.
- `UnloadResult.DiagnoseLeaks()` reports undisposed meters as `LeakKind.Meter` with the meter's
  name, and undisposed `ActivityListener`, `MeterListener` and `DiagnosticListener` subscriptions
  with plug-in callbacks as `LeakKind.TelemetryListener`.

## 0.4.0

### Breaking changes

- Every namespace starts with `EByte`: `Splicer` is now `EByte.Splicer`, `Splicer.AspNetCore` is
  `EByte.Splicer.AspNetCore` and `Splicer.Diagnostics` is `EByte.Splicer.Diagnostics`. Replace
  `using Splicer;` with `using EByte.Splicer;` (and so on). The public types keep their names and
  stay in these namespaces.
- Splicer finds `[SplicerPlugin]`, `[SplicerContract]` and `IPlugin` by their new full names
  (`EByte.Splicer.SplicerPluginAttribute`, ...). Plug-ins and contract assemblies, including ones
  that declare their own copy of `SplicerContractAttribute`, must be rebuilt against this version.
- The assemblies are named like their packages: `EByte.Splicer.dll`,
  `EByte.Splicer.Abstractions.dll`, `EByte.Splicer.AspNetCore.dll` and
  `EByte.Splicer.AspNetCore.Abstractions.dll`. A host that lists them in
  `SplicerOptions.SharedAssemblies` by name must use the new names. Attributes read through
  `PluginDescriptor.AssemblyAttributes` have the new full names too
  (`EByte.Splicer.AspNetCore.SplicerWebPluginAttribute`).
- The log category of `EByte.Splicer.AspNetCore` is `EByte.Splicer.AspNetCore` instead of
  `Splicer.AspNetCore`; update log level filters that name it.
- Some public parameters are named after their type now, which matters only for named arguments:
  `IPlugin.OnStarted(IServiceProvider serviceProvider)`, `PluginHost(SplicerOptions? splicerOptions)`
  and others.

### Other changes

- The repository follows the package names: `src/EByte.Splicer`, `tests/EByte.Splicer.Tests` and so
  on. Namespaces mirror the folders, and the build checks it (IDE0130). The internals of
  `EByte.Splicer` and `EByte.Splicer.AspNetCore` are grouped in subfolders (`Loading`, `Metadata`,
  `Lifecycle`, `Caches`, `Controllers`, ...). The samples are `EByte.Splicer.Samples.<folder>`;
  `Samples.HostContracts` and `Samples.WebHost` are now `HostContracts` and `WebHost`.
- Variables are named after their type (`PluginHost pluginHost`, not `host`).
- Methods have block bodies instead of `=>` expressions, and static fields use `_camelCase`
  like the others (no `s_`/`t_` prefix). Both rules are checked by the build.

## 0.3.0

### New

- Plug-in identity: `[assembly: SplicerPlugin("<GUID>", "<Key>")]` gives every plug-in an id that
  never changes and a programming key (such as `EByte.Postgres`) that is its address and namespace.
  Optional `DisplayName` and `Version`. All of it is on `PluginDescriptor` and `PluginInfo`. Loading a plug-in whose id or key is already in use fails.
- `EByte.Splicer.AspNetCore`: plug-in controller routes are put below `PluginControllerOptions.RoutePrefix`
  (default `api/[plugin]`, the key in lower case). `MapPluginStaticFiles("/apps")` serves each
  plug-in's `wwwroot` at `/apps/{key}/`, with 404 after unload and `ETag`/`no-cache` cache busting.
- `EByte.Splicer.AspNetCore.Abstractions`: `[assembly: SplicerWebPlugin(FrontendEntry = …, Icon = …)]`
  describes a plug-in's web frontend; `EByte.Splicer.AspNetCore` offers it as the extension
  properties `PluginDescriptor.FrontendEntry` and `PluginDescriptor.Icon`. Invalid paths are ignored
  with a warning.
- `PluginDescriptor.AssemblyAttributes`: every attribute of the main assembly, read from its metadata
  as plain values, so host integrations can read attributes of their own without loading the plug-in.
- `EByte.Splicer.Sdk`: `wwwroot/**` is copied into the plug-in folder (`SplicerCopyWwwroot`);
  optional `npm run build` before each build (`SplicerNpmBuild`).
- `PluginException.Loaded` and `PluginException.Unloaded`: when a plug-in fails to start during
  `LoadAll` or `Reload`, the plug-ins that did load and the old generation's `UnloadResult`.

### Breaking changes

- Every plug-in needs `[assembly: SplicerPlugin("<GUID>", "<Key>")]`; the attribute's single-id
  constructor is gone, and the assembly name is no longer used as the id.
- What used to be the string id is now the key: `PluginDescriptor.Id`, `PluginInfo.Id`,
  `PluginError.PluginId`, `LeakReport.PluginId`, `ExtensionsChangedEventArgs.PluginId` and
  `PluginEndpointMetadata.PluginId` are now `Key`/`PluginKey`, and the `pluginId` parameters of
  `PluginHost` are `pluginKey`. `PluginDescriptor.Id` and `PluginInfo.Id` are the new `Guid` ids.
- `Reload` refuses a folder that now contains a plug-in with another id.
- Plug-in controller routes moved below `/api/{key}/`; set `RoutePrefix` to choose another prefix.

- The packages target only `net11.0`; `net10.0` is no longer supported.
- `UnloadResult.StopErrors` is an `IReadOnlyList<PluginError>` instead of a list of exceptions. A
  `PluginError` holds the exception's type, message and full text as strings: the exception object
  of a plug-in would keep the plug-in in memory.
- `PluginException` no longer has an inner exception when plug-in code failed, for the same reason;
  the message contains the full exception text.
- A failed start no longer stops `LoadAll` or `Reload`: only the failed plug-in and the plug-ins that
  depend on it stay unloaded, the others are loaded. The `PluginException` is thrown at the end.
- A plug-in folder with two files that contain the same assembly (such as a `MyPlugin.old.dll`
  backup) is rejected with a `PluginException` that names both files.
- `PluginDescriptor.Version` drops the build metadata (`+<commit>`) of the informational version.
- `PluginHost.GetService<T>()` resolves from a new scope of the plug-in's container, like
  `GetServices` and `IExtensions<T>.GetAll`: transient and scoped instances are the caller's to dispose.
- `EByte.Splicer.Sdk` copies `wwwroot` with its own targets instead of `Content` items, so a
  plug-in's web files no longer flow into projects that reference the plug-in project.
- `LoadAll` also skips a folder that cannot be read (such as a broken DLL) and a plug-in whose
  dependencies are missing or incompatible, together with the plug-ins that depend on it, instead of
  loading nothing. The `PluginException` at the end lists the errors and the loaded plug-ins.
  Duplicate keys or ids and circular dependencies still fail the whole call.

### Fixed

- `IExtensions<T>.GetAll()` and `PluginHost.GetServices<T>()` no longer wait for the host's lock. A
  request that called them while its plug-in was unloaded made the drain time out, or deadlock with
  `Timeout.InfiniteTimeSpan`. They return neither a plug-in that is being unloaded nor one that is
  still starting.
- `PluginWatcher` loads the dependents of a plug-in again when its reload failed to start, once the
  plug-in loads again, even if the fix is deployed much later.
- `LoadAll` skips loaded folders by folder instead of by key, so a new release that changed its key
  no longer stops it.
- Host services: an open generic whose constraints do not fit no longer stops a closed registration
  of the same service from being forwarded; a host singleton with a transient of the same service
  type is created once instead of on every load.
- `IExtensions<T>` and `GetServices` find plug-ins that register an open generic (`IHandler<>`).
- `PluginWatcher` reloads a plug-in when a whole subfolder is moved in or out, and no longer
  overflows the stack when it restarts while its root folder is missing.
- ASP.NET Core: absolute routes written `/~/x` stay below the route prefix; unloading no longer
  clears the runtime's reflection caches (over 100 ms per unload); a static file that cannot be
  opened gives 404 instead of 500.
- `EByte.Splicer.Sdk`: `node_modules` is no longer compiled, and a multi-targeted plug-in runs
  `npm run build` once instead of once per framework in parallel.

## 0.2.0

- `EByte.Splicer.AspNetCore`: plug-ins add MVC controllers to a running ASP.NET Core application
  (`AddPluginControllers`, `MapPluginControllers`). See [docs/aspnetcore.md](docs/aspnetcore.md).

## 0.1.0

First release.
