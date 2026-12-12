// A web API that plug-ins extend at run time.
//
//   dotnet run --project samples/Samples.WebHost
//   curl localhost:5000/todos                      -> 404, no plug-in loaded yet
//   curl -X POST localhost:5000/plugins/TodoApi    -> loads the plug-in
//   curl localhost:5000/todos                      -> []
//   curl -X DELETE localhost:5000/plugins/TodoApi  -> unloads it and reports whether it left memory
using System.Reflection;
using Splicer;
using Splicer.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSplicer().AddPluginEndpoints();

var app = builder.Build();
var pluginDirectory = builder.Configuration["PluginDirectory"]
    ?? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "PluginDirectory").Value!;
var plugins = app.Services.GetRequiredService<PluginHost>();

app.MapPluginEndpoints();

var admin = app.MapGroup("/plugins");
admin.MapGet("/", () => plugins.Plugins.Select(p => p.Id));
admin.MapPost("/{name}", (string name) =>
{
    var folder = Path.Combine(pluginDirectory, name);
    if (!Directory.Exists(folder))
    {
        return Results.NotFound($"No plug-in folder '{folder}'.");
    }

    var plugin = plugins.Load(folder);
    return Results.Ok($"Loaded {plugin.Id}.");
});
admin.MapDelete("/{id}", (string id) =>
{
    if (!plugins.IsLoaded(id))
    {
        return Results.NotFound($"Plug-in '{id}' is not loaded.");
    }

    var result = plugins.Unload(id);
    return result.WaitForCollection()
        ? Results.Ok($"Unloaded {string.Join(", ", result.UnloadedPlugins)}; the assemblies are gone from memory.")
        : Results.Ok(string.Join(Environment.NewLine, result.DiagnoseLeaks()));
});

if (builder.Configuration["LoadPlugins"] is { } initial)
{
    foreach (var name in initial.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        plugins.Load(Path.Combine(pluginDirectory, name));
    }
}

app.Run();
