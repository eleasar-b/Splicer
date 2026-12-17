# Concepts

How Splicer finds, loads, connects and unloads plug-ins. For a first working example, start with
the [quick start](../README.md#quick-start).

## Plug-in folders

Each plug-in lives in its own folder. There is **no configuration file**: Splicer reads everything
it needs from the assemblies' metadata, without loading them.

- The main assembly is `<FolderName>.dll` (or the only DLL with a public `IPlugin` class).
- DLLs are loaded from a stream, so the files are not locked and can be replaced while the host
  runs.

## Plug-in identity

Every plug-in identifies itself with an assembly attribute:

```csharp
[assembly: SplicerPlugin("3f6c1a2e-8d4b-4f0a-9c3e-5b7d2e1f0a9c", "EByte.Postgres",
    DisplayName = "PostgreSQL")]
```

- The **id** (a GUID) is the plug-in's identity and never changes; attach persisted data,
  permissions and licenses to it.
- The **key** is its address and namespace: you unload and reload a plug-in by key, and the
  ASP.NET Core integration puts its routes and files below it. A plug-in may change its key in a
  later version, and a different plug-in that reuses a known key is recognized by its id.
- Keys are dot-separated segments of ASCII letters and digits, each starting with a letter (at most
  64 characters), compared case-insensitively.
- Loading a plug-in whose id or key is already in use fails.
- `DisplayName`, `Version`, `Description` and `Authors` are optional; all of it is on
  `PluginDescriptor`. Without them the descriptor falls back to the key for the display name and to
  the main assembly's attributes for the rest, which the project file sets:

  | Descriptor | Attribute property | Fallback (project file property) |
  |---|---|---|
  | `DisplayName` | `DisplayName` | the key |
  | `Version` | `Version` | informational version (`<Version>`), else assembly version |
  | `Description` | `Description` | `AssemblyDescriptionAttribute` (`<Description>`) |
  | `Authors` | `Authors` (comma-separated, as in NuGet) | `AssemblyCompanyAttribute` (`<Authors>` or `<Company>`) |

  So a project file with `<Description>` and `<Authors>` needs no code for them. The .NET SDK sets
  `Company` from `Authors`, and to the assembly name when neither is set; a company equal to the
  assembly name is therefore not taken as an author. If the author really has that name, use the
  attribute's `Authors` property. A contract package has no description and no authors.

Web plug-ins describe their frontend with a separate attribute of the ASP.NET Core integration
(`[assembly: SplicerWebPlugin]`, see [aspnetcore.md](aspnetcore.md)); the core knows nothing about
the web. A contract package needs no attribute: its key is its folder name.

## Shared assemblies

`EByte.Splicer.Abstractions`, Microsoft DI and any assembly the host names in
`SplicerOptions.SharedAssemblies` come from the default context, so host and plug-ins see the same
types.

## Contracts and dependencies

- **Contracts:** an assembly with interfaces for other plug-ins is marked with
  `[assembly: SplicerContract]`. The plug-in that ships it in its folder exports it.
- **Dependencies are inferred:** a plug-in that references a contract assembly (with
  `SplicerShared="true"`, so it does not ship a copy) depends on the plug-in that exports it. It
  gets exactly that assembly instance, so the interface types are identical and calls are plain
  .NET calls. Two plug-ins shipping the same contract are rejected. Dependencies are matched by
  contract assembly, never by id or key, so a plug-in that changes its key does not break its
  dependents.
- **Contract versions are checked on load:** a plug-in built against `Contracts 1.3` loads if the
  exporter provides `1.3` or a later `1.x`; a different major version or a lower version is
  rejected with a clear error instead of a `MissingMethodException` later.
- **Contract packages:** a folder that only contains contract assemblies (no `IPlugin`) is a
  package of its own. Use it for extension points that several plug-ins implement; unloading the
  package unloads all implementers first.

## Dependency injection

Splicer uses Microsoft.Extensions.DependencyInjection. Each plug-in registers its services in
`IPlugin.ConfigureServices(IServiceCollection)` and gets its **own container**, which is disposed
when the plug-in is unloaded. A plug-in's constructors can inject:

- host services whose type lives in a shared assembly, or that the host exposes with
  `options.ExposeHostService<T>()`,
- services of the plug-ins it depends on, if the service type lives in one of their contracts,
- its own services and `PluginInfo`,
- services the host makes for each plug-in with `options.AddPluginService<T>((hostServices, pluginInfo) => ...)`:
  every plug-in gets an instance of its own, made knowing which plug-in it is for, and disposed with
  the plug-in's container.

Singletons are passed on as instances, so unloading a plug-in never disposes a singleton that
belongs to the host or to a dependency. Open generic host services such as `ILogger<T>` are
supported when the host registers them by implementation type. Not supported yet: keyed and scoped
host services.

## Host setup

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

## Load phases

`pluginHost.LoadAll(root, filter)` loads only the plug-ins the filter accepts, so a host can load
its infrastructure plug-ins first, do its own work, and then load the rest. The filter sees each
folder's `PluginDescriptor` before anything is loaded, including the plug-in's assembly attributes,
so a host can read its own marker attribute and decide which plug-ins it trusts to go first.

Rejected folders are skipped without an error, already loaded folders are always skipped, and
folders that cannot be read are only reported by a call without a filter. A plug-in that depends on
a rejected plug-in that is not loaded yet fails as a missing dependency, so the filter must also
accept the contract packages the accepted plug-ins need.

```csharp
pluginHost.LoadAll("plugins", d => d.AssemblyAttributes.Any(a => a.TypeName == "MyApp.InfrastructureAttribute")
                                   && trustedIds.Contains(d.Id));
LoadSettings();                // the host's own step between the phases
pluginHost.LoadAll("plugins"); // everything else
```

## Inspecting plug-in folders

`PluginHost.Inspect(folder)` returns a folder's `PluginDescriptor` without loading any assembly,
and throws `PluginException` for a folder it cannot read. `PluginHost.InspectAll(root)` does it for
every folder that `LoadAll` would look at (subfolders with DLLs) and returns a `PluginInspection`
per folder with either the descriptor or the error message, so broken folders show up too. Whether
a plug-in is loaded is up to `pluginHost.IsLoaded(key)` or `pluginHost.Plugins`.

The descriptor also tells which services a plug-in provides and needs, read from metadata as well:
`ImplementedInterfaces` are the interfaces from other assemblies its classes implement,
`ServiceDependencies` the services its public constructors take (`Required`, `Optional` for nullable or
defaulted parameters or ones another constructor leaves out, `Many` for `IEnumerable<T>`), and `ContractTypes` the public interfaces of its
contract assemblies with their attributes. A host can mark service interfaces with its own attribute
and check before loading that every required service has a provider:

```csharp
var roles = descriptors.SelectMany(d => d.ContractTypes)
    .Where(c => c.Attributes.Any(a => a.TypeName == "MyApp.ServiceRoleAttribute"))
    .Select(c => c.Type);
```

`pluginHost.GetDependents(key)` lists the plug-ins that `Unload(key)` and `Reload(key)` would take
with them, directly and indirectly, in unload order and without the plug-in itself, so a host can
ask for confirmation first. It throws `PluginException` if the plug-in is not loaded.
`LoadAll(root, filter)` loads an unloaded plug-in again together with its dependents, since it
skips folders that are already loaded.

## Lifecycle

`IPlugin.ConfigureServices` → `OnStarted` → … → `OnStopping` → container disposed → load context
unloaded. The host raises `PluginLoaded`, `PluginUnloading` and `PluginUnloaded`.

## Unloading

`pluginHost.Unload("Greeter")` first stops and unloads every plug-in that depends on it.
`unloadResult.WaitForCollection()` checks that the assemblies are really gone from memory, and
`unloadResult.StillAlive` names the ones that are still being held.

The host must not hold plug-in objects either. A local variable that still points to a plug-in
service keeps the plug-in alive, so use plug-in services inside a method marked
`[MethodImpl(MethodImplOptions.NoInlining)]` and keep no references after it returns.

## Extension points

A plug-in that wants *all* implementations of an interface (for example every `IFormatter`)
injects `IExtensions<IFormatter>`. `GetAll()` returns the current implementations of all loaded
plug-ins, without a dependency on each implementer. `Changed` reports `Added` after an implementer
was loaded and `Removed` before one is unloaded. Do not store the instances; call `GetAll()` again.
Handlers are removed automatically when the subscribing plug-in is unloaded. The host gets the same
view with `pluginHost.GetExtensions<T>()`.

```csharp
internal sealed class FormatterPipeline(IExtensions<IFormatter> formatters) : IPipeline
{
    public string Run(string input)
    {
        return formatters.GetAll().Aggregate(input, (text, f) => f.Format(text));
    }
}
```

## Leak diagnostics

If `WaitForCollection()` returns false, `unloadResult.DiagnoseLeaks()` explains why. It searches
shared static fields, process-wide events, timers, the thread pool, host services and the plug-ins
that are still loaded for references into the unloaded plug-in and reports each chain with its kind
(`EventHandler`, `Timer`, `ThreadPoolWorkItem`, `StaticField`, `HostService`, `OtherPlugin`,
`Meter`, `TelemetryListener`) and a path, for example:

```text
Plug-in 'Leaky' is still in memory: The event EByte.Splicer.Samples.HostContracts.HostEvents.Tick still has the
handler EByte.Splicer.Samples.Leaky.LeakyPlugin.OnTick. Remove it in IPlugin.OnStopping.
```

A thread that is still running plug-in code cannot be seen from inside the process; the report then
says so and points to `dotnet-dump gcroot`.

## Telemetry

The runtime keeps every `Meter`, `ActivityListener`, `MeterListener` and `DiagnosticListener`
subscription in a process-wide list until it is disposed. A meter whose observable instrument calls
plug-in code therefore keeps the plug-in in memory; EF Core creates such a meter and never disposes
it. Splicer disposes these meters when it unloads the plug-in (after `OnStopping` and the plug-in's
container), unless `SplicerOptions.DisposePluginMeters` is false.

A meter counts as the plug-in's only if an instrument callback is plug-in code and no callback is
code of the host or another plug-in, so host meters with the same name stay. .NET has no public API
for an instrument's callback; Splicer reads it from a private field, and if a .NET version moves it,
no meter is disposed and a warning is traced.

Listeners and subscriptions with plug-in callbacks are not disposed automatically: dispose them in
`OnStopping`. `DiagnoseLeaks()` reports all of these as `Meter` or `TelemetryListener`. An
`ActivitySource` or `DiagnosticListener` the plug-in forgets to dispose does not hold it, because
they keep no plug-in code.

## Hot reload

`pluginHost.Reload("Greeter")` reloads a plug-in and its dependents from their folders. The new
files are read and checked first, so a broken or incompatible DLL leaves the running version in
place. If the new version fails while it starts (`OnStarted` throws), the old one is already
unloaded; the `PluginException` carries its `UnloadResult` in `Unloaded`.

`new PluginWatcher(pluginHost, "plugins")` does this automatically: a replaced DLL reloads its
plug-in, a new folder is loaded, a removed folder is unloaded. Events: `Reloaded`, `ReloadFailed`.
