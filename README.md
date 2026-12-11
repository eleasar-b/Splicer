# Splicer

A plug-in framework for modern .NET. Plug-ins are loaded at run time into their own collectible
`AssemblyLoadContext`s and can be **fully unloaded**, assemblies included. Plug-ins can use each
other directly through interfaces, without RPC.

> Status: prototype (step 1). Built with the .NET 10 SDK; the target is .NET 11
> (`dotnet build -p:SplicerTfm=net11.0`).

## Concept

- Each plug-in lives in its own folder with a `plugin.json`:
  ```jsonc
  { "id": "Shouter", "assembly": "Shouter.dll", "dependsOn": ["Greeter"], "exports": [] }
  ```
- **Shared assemblies** (`Splicer.Abstractions` and any the host names) come from the default
  context.
- **Exports:** a plug-in shares contract assemblies (e.g. `Greeter.Contracts`). Dependent plug-ins
  get exactly that instance, so the interface types are identical and calls are plain .NET calls.
- **Services:** `context.Provide<IGreeter>(...)` / `context.Require<IGreeter>()`. A plug-in may only
  use services of plug-ins it lists in `dependsOn`.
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
| `src/Splicer.Abstractions` | `IPlugin`, `IPluginContext` (shared with the host) |
| `src/Splicer` | `PluginHost`, load context, manifest |
| `samples/` | `Greeter` (provides `IGreeter`), `Shouter` (uses `IGreeter`), `Leaky` (intentional leak) |
| `tests/Splicer.Tests` | Tests for loading, plug-in references and unloading |

```sh
dotnet test
```
