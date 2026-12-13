# EByte.Splicer.Abstractions

The types that [Splicer](https://github.com/eleasar-b/splicer) hosts and plug-ins share:
`IPlugin`, `PluginInfo`, `IExtensions<T>`, `[assembly: SplicerContract]` and `[SplicerPlugin]`.

The host loads this assembly once, and every plug-in uses that copy. Plug-in projects therefore
reference it at compile time only. The easiest way to do that is the plug-in SDK, which adds the
reference for you:

```xml
<Project Sdk="EByte.Splicer.Sdk/0.3.0">
</Project>
```

Hosts get this package through `EByte.Splicer`.
