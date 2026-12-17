# Splicer

[![CI][ci-badge]][ci]
[![NuGet][nuget-badge]][nuget]
[![.NET 11][dotnet-badge]][dotnet]
[![License: MIT][license-badge]](LICENSE)

**Load .NET plug-ins at run time, and unload them completely.**

Splicer is a plug-in framework for modern .NET. Each plug-in runs in its own collectible
`AssemblyLoadContext`, gets its own dependency injection container and can use other plug-ins
through ordinary .NET interfaces. When you unload a plug-in, its assemblies really leave the
process, and if something still holds on to them, Splicer tells you what and where.

- **Real unloading.** Plug-in assemblies are collected after unloading; `WaitForCollection()`
  proves it, and dependents are unloaded first.
- **Plug-ins that use each other.** A plug-in calls another plug-in's services through shared
  contract interfaces: same types, plain method calls, no proxies, no RPC. Dependencies are
  inferred from assembly references, and contract versions are checked on load.
- **Leak diagnostics.** When a plug-in stays in memory, `DiagnoseLeaks()` names the event handler,
  timer, static field or meter that holds it, and how to fix it.
- **Standard dependency injection.** Every plug-in has its own
  `Microsoft.Extensions.DependencyInjection` container, with the host services you choose to share.
- **Hot reload.** Replace a DLL and `PluginWatcher` reloads the plug-in and its dependents. A broken
  build leaves the running version in place.
- **No manifest files.** Splicer reads everything from assembly metadata, without loading the code,
  so a host can list installed plug-ins with name, version, authors and description before it loads
  any of them.
- **ASP.NET Core.** Plug-ins add controllers and web frontends to a running application, and take
  them away again when they are unloaded.

> [!NOTE]
> Splicer is in early development (0.x) and targets .NET 11. Minor versions may contain breaking
> changes; each one is listed in the [changelog](CHANGELOG.md).

## Quick start

A host, a contract it shares with its plug-ins, and one plug-in. The complete example builds and
runs against the published packages.

**1. The contract**, a class library that the host and the plug-ins reference:

```csharp
namespace MyApp.Contracts;

public interface IGreeter
{
    string Greet(string name);
}
```

**2. The plug-in**, a class library that uses the `EByte.Splicer.Sdk` project SDK:

```xml
<Project Sdk="EByte.Splicer.Sdk/0.8.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <!-- Copy the plug-in into the host's plug-in folder after each build -->
    <SplicerDeployDirectory>../MyApp/bin/Debug/net11.0/plugins</SplicerDeployDirectory>
  </PropertyGroup>
  <ItemGroup>
    <!-- The host provides this assembly at run time: compile against it, do not copy it -->
    <ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" SplicerShared="true" />
  </ItemGroup>
</Project>
```

```csharp
using EByte.Splicer;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Contracts;

[assembly: SplicerPlugin("5b0c3f8e-2a7d-4e1b-9c46-1d8f0e7a3b52", "Hello")]

namespace Hello;

public sealed class HelloPlugin : IPlugin
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IGreeter, HelloGreeter>();
    }
}

internal sealed class HelloGreeter : IGreeter
{
    public string Greet(string name)
    {
        return $"Hello, {name}!";
    }
}
```

**3. The host**, a console app that references `MyApp.Contracts` and the library
(`dotnet add package EByte.Splicer`):

```csharp
using System.Runtime.CompilerServices;
using EByte.Splicer;
using Microsoft.Extensions.DependencyInjection;
using MyApp.Contracts;

var services = new ServiceCollection();
services.AddSplicer(o => o.SharedAssemblies.Add("MyApp.Contracts"));
using var serviceProvider = services.BuildServiceProvider();

var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
pluginHost.LoadAll(Path.Combine(AppContext.BaseDirectory, "plugins"));

Greet(pluginHost);                                       // Hello, world!

var unloadResult = pluginHost.Unload("Hello");
Console.WriteLine(unloadResult.WaitForCollection());     // True: the plug-in has left memory

// Plug-in objects live only inside this method, so nothing keeps them after the unload.
[MethodImpl(MethodImplOptions.NoInlining)]
static void Greet(PluginHost pluginHost)
{
    var greeter = pluginHost.GetService<IGreeter>()!;
    Console.WriteLine(greeter.Greet("world"));
}
```

Build the plug-in, then run the host. Next steps: [Concepts](docs/concepts.md) explains plug-in
identity, contracts and the lifecycle; [Plug-in SDK](docs/plugin-sdk.md) lists all build options.

## Packages

| Package | Version | Use it in | Contents |
|---|---|---|---|
| `EByte.Splicer` | [![NuGet][nuget-badge]][nuget] | Hosts | `PluginHost`, `AddSplicer`, `PluginWatcher`, leak diagnostics |
| `EByte.Splicer.Abstractions` | [![NuGet][abstractions-badge]][abstractions] | Hosts and plug-ins | `IPlugin`, `IExtensions<T>`, attributes; comes with the other packages |
| `EByte.Splicer.Sdk` | [![NuGet][sdk-badge]][sdk] | Plug-in projects | MSBuild project SDK that removes the plug-in boilerplate |
| `EByte.Splicer.AspNetCore` | [![NuGet][aspnetcore-badge]][aspnetcore] | ASP.NET Core hosts | Plug-in controllers and static files |
| `EByte.Splicer.AspNetCore.Abstractions` | [![NuGet][aspnetcore-abstractions-badge]][aspnetcore-abstractions] | Web plug-ins | `[assembly: SplicerWebPlugin]`: frontend entry and icon |

## Features

### Plug-ins that use each other

A plug-in that ships an assembly marked `[assembly: SplicerContract]` exports it. Another plug-in
that references that contract with `SplicerShared="true"` depends on the exporter, gets its
services injected and calls them directly. Unloading the exporter unloads its dependents first.

```csharp
// In the Shouter plug-in: IGreeter comes from the Greeter plug-in
internal sealed class ShoutCommand(IGreeter greeter) : ICommand
{
    public string Execute(string input)
    {
        return greeter.Greet(input).ToUpperInvariant();
    }
}
```

### Extension points

Inject `IExtensions<T>` to use *all* plug-ins that implement an interface, without depending on
each of them. The list follows plug-ins as they come and go. [More](docs/concepts.md#extension-points)

```csharp
internal sealed class FormatterPipeline(IExtensions<IFormatter> formatters) : IPipeline
{
    public string Run(string input)
    {
        return formatters.GetAll().Aggregate(input, (text, f) => f.Format(text));
    }
}
```

### Leak diagnostics

```csharp
var unloadResult = pluginHost.Unload("Leaky");
if (!unloadResult.WaitForCollection())
{
    foreach (var leakReport in unloadResult.DiagnoseLeaks())
    {
        Console.WriteLine(leakReport);
    }
}
```

```text
Plug-in 'Leaky' is still in memory: The event EByte.Splicer.Samples.HostContracts.HostEvents.Tick still has the
handler EByte.Splicer.Samples.Leaky.LeakyPlugin.OnTick. Remove it in IPlugin.OnStopping.
```

Splicer searches events, timers, the thread pool, static fields, host services, other plug-ins and
telemetry objects, and disposes the plug-in's leftover meters itself. [More](docs/concepts.md#leak-diagnostics)

### Hot reload

```csharp
using var pluginWatcher = new PluginWatcher(pluginHost, pluginDirectory);
pluginWatcher.ReloadFailed += (_, e) => Console.WriteLine($"{e.Directory}: {e.Error.Message}");
```

A replaced DLL reloads its plug-in and its dependents, a new folder is loaded, a removed folder is
unloaded. `pluginHost.Reload("Greeter")` does the same on demand. [More](docs/concepts.md#hot-reload)

### Managing plug-ins

An admin page can show every installed plug-in, loaded or not, and ask before unloading one that
others depend on. [More](docs/concepts.md#inspecting-plug-in-folders)

```csharp
foreach (var pluginInspection in PluginHost.InspectAll("plugins")) // loads nothing
{
    var pluginDescriptor = pluginInspection.Descriptor;
    Console.WriteLine(pluginDescriptor is null
        ? $"{pluginInspection.Directory}: {pluginInspection.Error}"
        : $"{pluginDescriptor.DisplayName} {pluginDescriptor.Version} by {pluginDescriptor.Authors}, loaded: {pluginHost.IsLoaded(pluginDescriptor.Key)}");
}

var dependents = pluginHost.GetDependents("Greeter"); // ["Shouter"]: unloaded together with Greeter
```

### ASP.NET Core

Plug-ins contribute ordinary attribute-routed controllers and a frontend in `wwwroot`:

```csharp
webApplicationBuilder.Services.AddSplicer().AddPluginControllers();
// ...
webApplication.MapPluginControllers();   // /api/{key}/todos
webApplication.MapPluginStaticFiles();   // /apps/{key}/index.js
```

Each plug-in's routes live below its key, so plug-ins cannot collide. Unloading removes the routes,
waits for running requests and clears the framework caches that would keep the plug-in in memory.
[More](docs/aspnetcore.md)

## Documentation

| Document | What it covers |
|---|---|
| [Concepts](docs/concepts.md) | Plug-in folders and identity, contracts, dependency injection, load phases, lifecycle, unloading, leak diagnostics, hot reload |
| [Plug-in SDK](docs/plugin-sdk.md) | The `EByte.Splicer.Sdk` project SDK and all its build options |
| [ASP.NET Core](docs/aspnetcore.md) | Plug-in controllers, static files, web plug-in metadata |
| [Changelog](CHANGELOG.md) | Changes between versions, including breaking ones |

## Samples

The [`samples`](samples) folder holds small plug-ins that the tests load and unload:

| Sample | Shows |
|---|---|
| `Greeter`, `Shouter`, `LoudGreeter` | One plug-in using another one's services |
| `Formatting.Contracts`, `UpperCase`, `Reverse`, `Pipeline` | A contract package and an extension point with several implementations |
| `Leaky`, `LeakyTimer`, `LeakyThread`, `LeakyMeter`, `LeakyListener` | Intentional leaks and what the diagnostics report |
| `ShouterV2`, `Faulty` | Contract version conflicts and plug-ins that fail on purpose |
| `WebHost` with `TodoApi`, `SlowApi` | A web API that plug-ins extend at run time |

Try the web host with `dotnet run --project samples/WebHost`; its [`Program.cs`](samples/WebHost/Program.cs)
lists the requests to load and unload a plug-in while it runs.

## Security

> [!CAUTION]
> An `AssemblyLoadContext` isolates dependencies, not code. Plug-ins run with full trust inside the
> host process, so only load plug-ins you trust.

## Contributing

Build with `dotnet test` (.NET 11 SDK). [CONTRIBUTING.md](CONTRIBUTING.md) describes the repository
layout and the package smoke test, and [CLAUDE.md](CLAUDE.md) holds the coding rules for humans and
AI agents.

## License

Splicer is licensed under the [MIT License](LICENSE).

[ci]: https://github.com/eleasar-b/splicer/actions/workflows/ci.yml
[ci-badge]: https://github.com/eleasar-b/splicer/actions/workflows/ci.yml/badge.svg
[dotnet]: https://dotnet.microsoft.com/download
[dotnet-badge]: https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet
[license-badge]: https://img.shields.io/badge/license-MIT-blue
[nuget]: https://www.nuget.org/packages/EByte.Splicer
[nuget-badge]: https://img.shields.io/nuget/v/EByte.Splicer?logo=nuget&label=NuGet&color=004880
[abstractions]: https://www.nuget.org/packages/EByte.Splicer.Abstractions
[abstractions-badge]: https://img.shields.io/nuget/v/EByte.Splicer.Abstractions?logo=nuget&label=NuGet&color=004880
[sdk]: https://www.nuget.org/packages/EByte.Splicer.Sdk
[sdk-badge]: https://img.shields.io/nuget/v/EByte.Splicer.Sdk?logo=nuget&label=NuGet&color=004880
[aspnetcore]: https://www.nuget.org/packages/EByte.Splicer.AspNetCore
[aspnetcore-badge]: https://img.shields.io/nuget/v/EByte.Splicer.AspNetCore?logo=nuget&label=NuGet&color=004880
[aspnetcore-abstractions]: https://www.nuget.org/packages/EByte.Splicer.AspNetCore.Abstractions
[aspnetcore-abstractions-badge]: https://img.shields.io/nuget/v/EByte.Splicer.AspNetCore.Abstractions?logo=nuget&label=NuGet&color=004880
