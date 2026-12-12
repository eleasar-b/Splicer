# EByte.Splicer.AspNetCore.Abstractions

The type that [Splicer](https://github.com/eleasar-b/splicer) plug-ins use to add ASP.NET Core
endpoints to a host: `IEndpointModule`.

```csharp
public sealed class TodoEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder endpoints)
        => endpoints.MapGet("/todos", (ITodoStore store) => store.All());
}

public sealed class TodoPlugin : IPlugin
{
    public void ConfigureServices(IServiceCollection services)
        => services
            .AddSingleton<ITodoStore, TodoStore>()
            .AddSingleton<IEndpointModule, TodoEndpoints>();
}
```

The host provides this assembly at run time, so plug-in projects reference the package with
`SplicerShared="true"` (the plug-in SDK does that for you) and add
`<FrameworkReference Include="Microsoft.AspNetCore.App" />`. Hosts get it through
`EByte.Splicer.AspNetCore`.
