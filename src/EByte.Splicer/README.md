# EByte.Splicer

A plug-in framework for modern .NET whose main feature is unloading plug-ins **completely** at
run time. Each plug-in runs in its own collectible `AssemblyLoadContext`; plug-ins can use each
other directly through interfaces, without RPC.

```csharp
services.AddSplicer(o => o.SharedAssemblies.Add("MyApp.Contracts"));

var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
pluginHost.LoadAll("plugins");
var commands = pluginHost.GetServices<ICommand>();

var unloadResult = pluginHost.Unload("Greeter");   // also unloads the plug-ins that depend on it
bool gone = unloadResult.WaitForCollection(); // true once the assemblies are out of memory
```

Features: dependency injection with one container per plug-in, contract version checks,
extension points (`IExtensions<T>`), load phases (`LoadAll(root, filter)`), leak diagnostics (`unloadResult.DiagnoseLeaks()`) and hot reload
(`PluginWatcher`).

Build plug-ins with the project SDK `EByte.Splicer.Sdk`. Documentation:
<https://github.com/eleasar-b/splicer>.

`AssemblyLoadContext` is not a security sandbox: only load plug-ins you trust.
