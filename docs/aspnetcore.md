# ASP.NET Core: plug-ins that add controllers

`EByte.Splicer.AspNetCore` lets plug-ins add ordinary MVC controllers to a running ASP.NET Core
application. A plug-in's controllers appear when it is loaded and disappear when it is unloaded,
and the plug-in still leaves memory completely.

## Host

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSplicer().AddPluginControllers(o => o.DrainTimeout = TimeSpan.FromSeconds(10));

var app = builder.Build();
app.UseAuthorization();
app.MapPluginControllers();          // optionally .RequireAuthorization(), .AddEndpointFilter(...)

var plugins = app.Services.GetRequiredService<PluginHost>();
plugins.LoadAll("plugins");          // before or after MapPluginControllers, or any time later
app.Run();
```

- `AddPluginControllers` must come after `AddSplicer`. It calls `AddControllers()` unless the host
  already did (`AddControllers`, `AddMvc`, ...) and exposes `ILoggerFactory` and `ILogger<T>` to
  the plug-ins.
- `MapPluginControllers` maps the controllers of the host and of all plug-ins (it calls
  `MapControllers`). It returns a convention builder that applies to plug-in controllers only.
  Conventions apply to plug-ins loaded after they were added, so add them before loading plug-ins.
- Every plug-in endpoint carries `PluginEndpointMetadata` with the plug-in id.

## Plug-in

A plug-in needs no Splicer-specific API for its controllers. It references the ASP.NET Core shared
framework, which always comes from the host:

```xml
<Project Sdk="EByte.Splicer.Sdk/0.2.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
</Project>
```

```csharp
public sealed class TodoApiPlugin : IPlugin
{
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<TodoStore>().AddScoped<RequestStamp>();
}

[ApiController]
[Route("todos")]
public sealed class TodosController(TodoStore store) : ControllerBase
{
    [HttpGet]
    public IReadOnlyList<TodoItem> GetAll() => store.All();

    [HttpGet("{id:int}")]
    public ActionResult<TodoItem> Get(int id) => store.Find(id) is { } item ? item : NotFound();
}
```

MVC finds the controllers in the plug-in's main assembly the usual way (public, non-abstract,
named `*Controller` or marked `[Controller]`). Use attribute routing. The complete sample is `samples/TodoApi`, with the
host `samples/Samples.WebHost`.

## Dependency injection

Each request to a plug-in controller runs in a **new scope of the plug-in's own container**.
`HttpContext.RequestServices` resolves the plug-in's services first and the host's request
services second, so controller constructors, `[FromServices]` parameters and filters can use:

- the plug-in's singletons, scoped services (one instance per request, disposed at its end) and
  transients,
- everything the plug-in's container gets from Splicer (exposed host services, services of
  dependencies, `PluginInfo`, `IExtensions<T>`),
- any other host service, including scoped ones such as a `DbContext`.

Service types built on plug-in types, such as `ILogger<TodosController>` or
`IOptions<TodoSettings>`, are never taken from the host's container: it would cache them and keep
the plug-in in memory. The plug-in's container builds them if the host exposes the open generic
type (`ExposeHostService(typeof(ILogger<>))`; `AddPluginControllers` does that for logging).

## Unloading

When a plug-in is being unloaded (`PluginUnloading`), Splicer

1. removes the plug-in's application part and signals MVC through an
   `IActionDescriptorChangeProvider`, so the actions disappear and new requests get 404,
2. waits until the requests that are still running in the plug-in's controllers have finished, at
   most `DrainTimeout` (default ten seconds); after that it logs a warning and unloads anyway, and
   the plug-in stays in memory until those requests end (Splicer then clears the caches again),
3. removes the plug-in's types from the caches of ASP.NET Core, MVC and System.Text.Json (see
   below),
4. lets the host stop the plug-in, dispose its container and unload its load context.

Unloading runs while the plug-in host holds its lock. A plug-in request that calls `PluginHost`
during that time waits for the unload, so the drain times out; avoid calling the host from
plug-in controllers.

## Framework caches

ASP.NET Core, MVC and System.Text.Json remember the types they have seen in process-wide caches.
Each of them would keep an unloaded plug-in in memory; the integration tests
(`tests/Splicer.AspNetCore.Tests`) check that the plug-in is really collected.

| Cache | What Splicer does |
|---|---|
| Caches with a hot reload handler (`[MetadataUpdateHandler]`): System.Text.Json's `JsonSerializerOptions` caches, MVC's model metadata and controller property activators, and more. | Splicer calls the handlers' `ClearCache` after an unload, as `dotnet watch` does after a code change. MVC's own handler exists only under `dotnet watch`, so Splicer creates it. The caches refill on demand. |
| System.Text.Json's reflection emitter caches constructors and accessors; stale entries are evicted only when metadata is built for some type. | After an unload, Splicer builds metadata for a small type of its own about 1.5 and 5 seconds later, which evicts the plug-in's entries. |
| MVC's `ModelBinderFactory` and the validator cache of `ObjectModelValidator`. | Cleared through reflection (private fields). |
| `TypeDescriptor` (used by model binding for type converters) keeps per-type data in static tables. | Entries for types from collectible assemblies are removed through reflection. |
| ASP.NET Core's `ParameterBindingMethodCache` remembers how to bind each parameter type and has no API to clear it. | Entries for types from collectible assemblies are removed through reflection. |
| Servers reuse `HttpContext` for the next request on a connection; until then it references the last endpoint, and the form feature may too. | After the request has run, the endpoint on the `HttpContext` is replaced with a stub that only holds the route template (for logging and metrics) and the plug-in id; the form feature is replaced with one that holds only the parsed form. |

The reflection-based steps depend on private implementation details. If a future ASP.NET Core
version changes them, Splicer skips the step and the integration tests show the leak, so run them
against every new .NET version.

## Not supported yet

- Razor Pages, views and view components (only controllers that return data).
- Conventional routes (`MapControllerRoute`) are not tested with plug-in controllers; use attribute
  routing.
- Updating OpenAPI documents when plug-ins come and go.
- Cancelling long-running requests (streaming, WebSockets) when the drain timeout expires; actions
  should watch `HttpContext.RequestAborted`.
