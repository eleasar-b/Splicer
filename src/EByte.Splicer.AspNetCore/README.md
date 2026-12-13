# EByte.Splicer.AspNetCore

ASP.NET Core integration for [Splicer](https://github.com/eleasar-b/splicer): plug-ins add
ordinary MVC controllers and web frontends to a running application, and unloading a plug-in
removes them again.

```csharp
webApplicationBuilder.Services.AddSplicer().AddPluginControllers();

var webApplication = webApplicationBuilder.Build();
webApplication.MapPluginControllers();   // routes below /api/{key}/
webApplication.MapPluginStaticFiles();   // wwwroot at /apps/{key}/
webApplication.Services.GetRequiredService<PluginHost>().LoadAll("plugins");
webApplication.Run();
```

Plug-ins ship attribute-routed controllers (`[ApiController]`, `[Route]`, `ControllerBase`) and need
no Splicer-specific API for them. Each request runs in a new scope of the plug-in's own container,
with host services as a fallback. Before a plug-in is unloaded, its controllers are removed,
in-flight requests are drained (with a timeout) and the plug-in's types are removed from framework
caches, so the plug-in leaves memory completely.

Documentation: <https://github.com/eleasar-b/splicer/blob/main/docs/aspnetcore.md>.
