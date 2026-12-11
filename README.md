# Splicer

A plug-in framework for modern .NET. Plug-ins are loaded at run time into their own collectible
`AssemblyLoadContext`s and can be **fully unloaded**, assemblies included. Plug-ins can use each
other directly through interfaces, without RPC.

> Status: prototype (step 1). Built with the .NET 10 SDK; the target is .NET 11
> (`dotnet build -p:SplicerTfm=net11.0`).

## Concept

- Each plug-in lives in its own folder. **No configuration file**: Splicer reads everything it
  needs from the assemblies' metadata, without loading them.
  - The main assembly is `<FolderName>.dll` (or the only DLL with a public `IPlugin` class).
  - The id is the assembly name, unless `[assembly: SplicerPlugin("...")]` overrides it.
- **Shared assemblies** (`Splicer.Abstractions`, Microsoft DI and any the host names) come from
  the default context.
- **Contracts:** an assembly with interfaces for other plug-ins is marked with
  `[assembly: SplicerContract]`. The plug-in that ships it in its folder exports it.
- **Dependencies are inferred:** a plug-in that references a contract assembly (with
  `Private="false"`, so it does not ship a copy) depends on the plug-in that exports it. It gets
  exactly that assembly instance, so the interface types are identical and calls are plain .NET
  calls. Two plug-ins shipping the same contract are rejected.
- **Dependency injection:** Splicer uses Microsoft.Extensions.DependencyInjection. Each plug-in
  registers its services in `IPlugin.ConfigureServices(IServiceCollection)` and gets its **own
  container**, which is disposed when the plug-in is unloaded. A plug-in's constructors can inject:
  - host services whose type lives in a shared assembly, or that the host exposes with
    `options.ExposeHostService<T>()`,
  - services of the plug-ins it depends on, if the service type lives in one of their contracts,
  - its own services and `PluginInfo`.

  Singletons are passed on as instances, so unloading a plug-in never disposes a singleton that
  belongs to the host or to a dependency. Not supported yet: open generics (e.g. `ILogger<T>`),
  keyed and scoped services.
- **Host setup:**
  ```csharp
  services.AddSplicer(o => o.SharedAssemblies.Add("MyApp.Contracts"));
  var host = provider.GetRequiredService<PluginHost>();
  host.LoadAll("plugins");
  var commands = host.GetServices<ICommand>();
  ```
- **Cascading unload:** `host.Unload("Greeter")` first stops and unloads every plug-in that depends
  on it. `result.WaitForCollection()` checks that the assemblies are really gone from memory, and
  `result.StillAlive` names the ones that are still being held.
- DLLs are loaded from a stream, so the files are not locked.

## Security

`AssemblyLoadContext` isolates dependencies but is **not a security sandbox**. Plug-ins run with
full trust inside the host process. Only load plug-ins you trust.

## Layout

| Path | Contents |
|---|---|
| `src/Splicer.Abstractions` | `IPlugin`, `PluginInfo`, `[SplicerContract]`, `[SplicerPlugin]` (shared with the host) |
| `src/Splicer` | `PluginHost`, `AddSplicer`, load context, metadata inspection |
| `samples/` | `Greeter` (provides `IGreeter`), `Shouter` (uses `IGreeter`), `Leaky` (intentional leak) |
| `tests/Splicer.Tests` | Tests for loading, plug-in references and unloading |

```sh
dotnet test
```
