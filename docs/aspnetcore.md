# ASP.NET Core: plug-ins that add endpoints

`EByte.Splicer.AspNetCore` lets plug-ins add Minimal API endpoints to a running ASP.NET Core
application. The endpoints appear when a plug-in is loaded and disappear when it is unloaded,
and the plug-in still leaves memory completely.

## Host

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSplicer().AddPluginEndpoints(o => o.DrainTimeout = TimeSpan.FromSeconds(10));

var app = builder.Build();
app.UseAuthorization();
app.MapPluginEndpoints();            // optionally .RequireAuthorization(), .AddEndpointFilter(...)

var plugins = app.Services.GetRequiredService<PluginHost>();
plugins.LoadAll("plugins");          // before or after MapPluginEndpoints, or any time later
app.Run();
```

- `AddPluginEndpoints` must come after `AddSplicer`. It shares `Splicer.AspNetCore.Abstractions`
  with the plug-ins and exposes `ILoggerFactory` and `ILogger<T>` to them.
- `MapPluginEndpoints` returns a convention builder for all plug-in endpoints. Conventions apply
  to plug-ins loaded after they were added, so add them before loading plug-ins.
- Every plug-in endpoint carries `PluginEndpointMetadata` with the plug-in id.

## Plug-in

```xml
<Project Sdk="EByte.Splicer.Sdk/0.2.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="EByte.Splicer.AspNetCore.Abstractions" Version="0.2.0" />
  </ItemGroup>
</Project>
```

The SDK never copies `EByte.Splicer.AspNetCore.Abstractions` into the plug-in folder, and the
ASP.NET Core assemblies come from the host's shared framework.

```csharp
public sealed class TodoApiPlugin : IPlugin
{
    public void ConfigureServices(IServiceCollection services)
        => services
            .AddSingleton<TodoStore>()
            .AddScoped<RequestStamp>()
            .AddSingleton<IEndpointModule, TodoEndpoints>();
}

public sealed class TodoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var todos = endpoints.MapGroup("/todos");
        todos.MapGet("/", (TodoStore store) => store.All());
        todos.MapPost("/", (NewTodo todo, TodoStore store) => TypedResults.Created(...));
    }
}
```

The complete sample is `samples/TodoApi`, with the host `samples/Samples.WebHost`.

## Dependency injection

Each request to a plug-in endpoint runs in a **new scope of the plug-in's own container**.
`HttpContext.RequestServices` resolves the plug-in's services first and the host's request
services second, so a handler can inject:

- the plug-in's singletons, scoped services (one instance per request, disposed at its end) and
  transients,
- everything the plug-in's container gets from Splicer (exposed host services, services of
  dependencies, `PluginInfo`, `IExtensions<T>`),
- any other host service, including scoped ones such as a `DbContext`.

Service types built on plug-in types, such as `ILogger<TodoEndpoints>` or `IOptions<TodoSettings>`,
are never taken from the host's container: it would cache them and keep the plug-in in memory. The
plug-in's container builds them if the host exposes the open generic type
(`ExposeHostService(typeof(ILogger<>))`; `AddPluginEndpoints` does that for logging).

## Unloading

When a plug-in is being unloaded (`PluginUnloading`), Splicer

1. removes the plug-in's endpoints and tells routing through the data source's change token, so
   new requests get 404,
2. waits until the requests that are still running in the plug-in's endpoints have finished, at
   most `DrainTimeout` (default ten seconds); after that it logs a warning and unloads anyway, and
   the plug-in stays in memory until those requests end,
3. removes the plug-in's types from the caches of ASP.NET Core and System.Text.Json (see below),
4. lets the host stop the plug-in, dispose its container and unload its load context.

Unloading runs while the plug-in host holds its lock. A plug-in request that calls `PluginHost`
during that time waits for the unload, so the drain times out; avoid calling the host from
plug-in endpoints.

## Framework caches

ASP.NET Core and System.Text.Json remember the types they have seen in process-wide caches. Each of
them would keep an unloaded plug-in in memory; the integration tests (`tests/Splicer.AspNetCore.Tests`)
check that the plug-in is really collected.

| Cache | What Splicer does |
|---|---|
| The host's `JsonOptions` (`Microsoft.AspNetCore.Http.Json`) cache the metadata of every serialized type. | Each plug-in gets its own copy of the host's JSON options, dropped with the plug-in. |
| System.Text.Json's reflection emitter caches constructors and accessors; stale entries are evicted only when metadata is built for some type. | After an unload, Splicer builds metadata for a small type of its own about 1.5 and 5 seconds later, which evicts the plug-in's entries. |
| Minimal APIs' `ParameterBindingMethodCache` remembers how to bind each parameter type and has no API to clear it. | Splicer removes the entries for types from collectible assemblies through reflection. If a future ASP.NET Core version changes the cache, this does nothing and the integration tests show the leak. |
| Servers reuse `HttpContext` for the next request on a connection; until then it references the last endpoint. | After the request delegate has run, the endpoint on the `HttpContext` is replaced with a stub that only holds the route template (for logging and metrics) and the plug-in id. |

## Not supported yet

- MVC controllers and Razor Pages (`ApplicationPartManager` caches a lot and is hard to unload).
- Updating OpenAPI documents when plug-ins come and go.
- Cancelling long-running requests (streaming, WebSockets) when the drain timeout expires; handlers
  should watch `HttpContext.RequestAborted`.
