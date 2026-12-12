# EByte.Splicer.AspNetCore

ASP.NET Core integration for [Splicer](https://github.com/eleasar-b/splicer): plug-ins add
Minimal API endpoints to a running application, and unloading a plug-in removes them again.

```csharp
builder.Services.AddSplicer().AddPluginEndpoints();

var app = builder.Build();
app.MapPluginEndpoints();
app.Services.GetRequiredService<PluginHost>().LoadAll("plugins");
app.Run();
```

Plug-ins implement `IEndpointModule` from `EByte.Splicer.AspNetCore.Abstractions`. Each request
runs in a new scope of the plug-in's own container, with host services as a fallback. Before a
plug-in is unloaded, its endpoints are removed, in-flight requests are drained (with a timeout) and
the plug-in's types are removed from framework caches, so the plug-in leaves memory completely.

Documentation: <https://github.com/eleasar-b/splicer/blob/main/docs/aspnetcore.md>.
