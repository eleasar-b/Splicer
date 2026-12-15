# ASP.NET Core: plug-ins that add controllers and frontends

`EByte.Splicer.AspNetCore` lets plug-ins add ordinary MVC controllers and static files (such as a
web frontend) to a running ASP.NET Core application. A plug-in's controllers and files appear when
it is loaded and disappear when it is unloaded, and the plug-in still leaves memory completely.

## Host

```csharp
var webApplicationBuilder = WebApplication.CreateBuilder(args);
webApplicationBuilder.Services.AddSplicer().AddPluginControllers(o => o.DrainTimeout = TimeSpan.FromSeconds(10));

var webApplication = webApplicationBuilder.Build();
webApplication.UseAuthorization();
webApplication.MapPluginControllers();          // optionally .RequireAuthorization(), .AddEndpointFilter(...)
webApplication.MapPluginStaticFiles();          // each plug-in's wwwroot at /apps/{key}/

var pluginHost = webApplication.Services.GetRequiredService<PluginHost>();
pluginHost.LoadAll("plugins");          // before or after MapPluginControllers, or any time later
webApplication.Run();
```

- `AddPluginControllers` must come after `AddSplicer`. It calls `AddControllers()` unless the host
  already did (`AddControllers`, `AddMvc`, ...) and exposes `ILoggerFactory` and `ILogger<T>` to
  the plug-ins.
- `MapPluginControllers` maps the controllers of the host and of all plug-ins (it calls
  `MapControllers`). It returns a convention builder that applies to plug-in controllers only.
  Conventions apply to plug-ins loaded after they were added, so add them before loading plug-ins.
- Every plug-in endpoint carries `PluginEndpointMetadata` with the plug-in key.
- `MapPluginStaticFiles` needs only `AddSplicer`; see [Static files](#static-files).

## Plug-in

A plug-in needs no Splicer-specific API for its controllers. It references the ASP.NET Core shared
framework, which always comes from the host:

```xml
<Project Sdk="EByte.Splicer.Sdk/0.7.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <!-- Only for [assembly: SplicerWebPlugin], see "Static files" -->
    <PackageReference Include="EByte.Splicer.AspNetCore.Abstractions" Version="0.7.0" />
  </ItemGroup>
</Project>
```

```csharp
[assembly: SplicerPlugin("0f3e5a8c-2b1d-4c6e-9a7f-1d2c3b4a5e6f", "TodoApi")]
[assembly: SplicerWebPlugin(FrontendEntry = "index.js")]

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
host `samples/WebHost`.

## Routes

Every route of a plug-in controller is put below the plug-in's prefix, by an MVC application model
convention. The prefix is `PluginControllerOptions.RoutePrefix` with `[plugin]` replaced by the
plug-in's key in lower case; the default is `api/[plugin]`, so `[Route("todos")]` in the plug-in
with the key `TodoApi` becomes `/api/todoapi/todos`.

- Keys are written in lower case in URLs and in generated links (`CreatedAtAction`, `LinkGenerator`).
  Routing ignores case, so `/api/TodoApi/todos` works as well.
- Absolute routes (`[HttpGet("/health")]`, `~/health`, `/~/health`) are put below the prefix too
  (`/api/todoapi/health`), so that plug-ins do not collide with each other or with the host by
  accident.
- The prefix prevents accidental collisions; it is **not a security boundary**. A plug-in can still
  change its routes afterwards, for example with its own attribute conventions on a controller,
  which MVC applies after Splicer's, and so take over a host route. See [Security](#security).
- The prefix must contain `[plugin]`, otherwise plug-ins could collide again:
  `AddPluginControllers(o => o.RoutePrefix = "plugins/[plugin]/api")`.
- The key may change between versions of a plug-in, and with it its URLs. Clients that must not
  break can redirect old URLs in the host.

## Static files

`MapPluginStaticFiles(pathPrefix = "/apps")` serves each loaded plug-in's `wwwroot` folder at
`{pathPrefix}/{key}/`, for example `/apps/todoapi/index.js`. The plug-in SDK copies `wwwroot` into
the plug-in folder (see [docs/plugin-sdk.md](plugin-sdk.md)).

A plug-in describes its frontend with `[assembly: SplicerWebPlugin(FrontendEntry = "index.js", Icon = "icon.svg")]`
from the small `EByte.Splicer.AspNetCore.Abstractions` package. The core packages know nothing
about the web: Splicer reads every attribute of the main assembly from its metadata
(`PluginDescriptor.AssemblyAttributes`), and this package offers the two paths as the extension
properties `PluginDescriptor.FrontendEntry` and `PluginDescriptor.Icon` (namespace
`EByte.Splicer.AspNetCore`). They are relative to `wwwroot`, so an application shell can build URLs such
as `/apps/{key.ToLowerInvariant()}/{FrontendEntry}` and load the entry module with `import()`.
A path that leaves `wwwroot` or contains `%`, `?`, `#` or `:` is ignored (null), and
`MapPluginStaticFiles` logs a warning when such a plug-in is loaded.

- The key in the URL is matched case-insensitively; the lower-case form is the canonical one.
- A plug-in's files get 404 as soon as it starts unloading. Requests never wait for the plug-in
  host's lock: the file endpoint follows the host through its load and unload events and keeps only
  descriptors (strings), never plug-in objects.
- Files are opened with `FileShare.ReadWrite | FileShare.Delete`, so a running download never
  blocks deploying a new version, on Windows too.
- **Cache busting:** every response has `Cache-Control: no-cache` and an `ETag` made from the
  file's last write time and size. Browsers revalidate each time (a cheap 304 while nothing changed)
  and get the new file right after a reload. A shell that imports a new version of a module
  without reloading the page must use a new URL, because browsers keep imported modules for the
  life of the page; append `?v={Version}` or similar to the entry module.
- Paths that leave `wwwroot`, missing files and unknown file types (as decided by
  `FileExtensionContentTypeProvider`) get 404. Directory listings and default documents are not
  served. `HEAD` and range requests are supported.
- The method returns a convention builder for the file endpoint, for example
  `.RequireAuthorization()`.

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

Everything else comes from the plug-in's container first and from the host's second, so what a
plug-in registers itself wins, ASP.NET Core services included (for example its own
`IAuthorizationHandler`s). The exception are options of ASP.NET Core types such as
`IOptions<JsonOptions>`: they come from the host unless the plug-in configures them itself
(`Configure<JsonOptions>(...)`), so a plug-in that calls `AddOptions()` does not hide the
application's settings with defaults. A plug-in that calls `AddLogging()` gets its own logger
factory without the host's providers; use the forwarded `ILogger<T>` instead.

## Security

Plug-ins run in the application's process with its full permissions; Splicer is not a sandbox.
Load only plug-ins you trust. In particular, a plug-in controller can

- add endpoints in other ways than controllers (for example middleware it registers through host
  services), which the route prefix does not cover, and
- carry `[AllowAnonymous]`, which overrides `RequireAuthorization()` on `MapPluginControllers()`,
- change its routes after Splicer has put them below the prefix (for example with an attribute that
  implements `IControllerModelConvention`), so the prefix is no namespace guarantee.

`MapPluginControllers().RequireAuthorization()` protects the controllers only. The plug-in files
under `/apps/...` are a separate endpoint: protect them with `MapPluginStaticFiles().RequireAuthorization()`
or the fallback policy.

To require authentication for every endpoint unless it opts out, set
`AuthorizationOptions.FallbackPolicy`. Protect the endpoints that load and unload plug-ins like any other
administrative API (the sample maps them in the Development environment only).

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

Unloading runs while the plug-in host holds its lock. `IExtensions<T>.GetAll()` and
`PluginHost.GetServices<T>()` do not take that lock, so requests can call them during an unload;
they do not return a plug-in that is being unloaded or is still starting. A plug-in request that calls any other
`PluginHost` member during that time waits for the unload, so the drain times out; avoid calling
those from plug-in controllers. Plug-ins are drained one after the other, so unloading a plug-in with
dependents can take up to `DrainTimeout` once per plug-in. `Timeout.InfiniteTimeSpan` waits until
the requests have ended. When the application stops, all plug-ins are unloaded while the host's
services still work.

A failing cleanup step (for example a third-party hot reload handler that throws) is logged as a
warning and does not stop the unload.

MVC's actions are built once when `MapPluginControllers` runs; afterwards only the rebuild that
Splicer triggers reads the application parts. Other code that reads
`ApplicationPartManager.ApplicationParts` while a plug-in is loaded or unloaded (ApiExplorer, view
components) is not synchronized with those changes.

## Framework caches

ASP.NET Core, MVC and System.Text.Json remember the types they have seen in process-wide caches.
Each of them would keep an unloaded plug-in in memory; the integration tests
(`tests/EByte.Splicer.AspNetCore.Tests`) check that the plug-in is really collected.

| Cache | What Splicer does |
|---|---|
| Caches with a hot reload handler (`[MetadataUpdateHandler]`): System.Text.Json's `JsonSerializerOptions` caches, MVC's model metadata and controller property activators, and more. | Splicer calls the handlers' `ClearCache` after an unload, as `dotnet watch` does after a code change. MVC's own handler exists only under `dotnet watch`, so Splicer creates it. The caches refill on demand. |
| System.Text.Json's reflection emitter caches constructors and accessors; stale entries are evicted only when metadata is built for some type. | After an unload, Splicer builds metadata for a small type of its own about 1.5 and 5 seconds later, which evicts the plug-in's entries. |
| MVC's `ModelBinderFactory` and the validator cache of `ObjectModelValidator`. | Cleared through reflection (private fields). |
| `TypeDescriptor` (used by model binding for type converters) keeps per-type data in static tables. | Entries for types from collectible assemblies are removed through reflection. |
| ASP.NET Core's `ParameterBindingMethodCache` remembers how to bind each parameter type and has no API to clear it. | Entries for types from collectible assemblies are removed through reflection. |
| Servers reuse `HttpContext` for the next request on a connection; until then it references the last endpoint, and the form feature may too. | After the request has run, the endpoint on the `HttpContext` is replaced with a stub that only holds the route template (for logging and metrics) and the plug-in key; the form feature is replaced with one that holds only the parsed form. |

The reflection-based steps depend on private implementation details. If a future ASP.NET Core
version changes them, Splicer skips the step and logs a warning when `MapPluginControllers` runs;
`FrameworkCacheTargetTests` and the leak tests fail, so run them against every new .NET version.

## Not supported yet

- Razor Pages, views and view components (only controllers that return data).
- Conventional routes (`MapControllerRoute`) are not tested with plug-in controllers; use attribute
  routing.
- Updating OpenAPI documents when plug-ins come and go. ApiExplorer also keeps the descriptions of
  an unloaded plug-in's actions, and with them the plug-in, until it is read again.
- Cancelling long-running requests (streaming, WebSockets) when the drain timeout expires; actions
  should watch `HttpContext.RequestAborted`.
