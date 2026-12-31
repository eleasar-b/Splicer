// A web API that plug-ins extend at run time.
//
//   dotnet run --project samples/WebHost   (launchSettings.json selects Development, which maps /plugins)
//   curl localhost:5000/api/todoapi/todos          -> [] (appsettings.json loads TodoApi at start)
//   curl localhost:5000/apps/todoapi/index.js      -> the plug-in's frontend entry module
//   curl -X DELETE -H "X-Splicer-Admin: 1" localhost:5000/plugins/TodoApi  -> unloads it and reports whether it left memory
//   curl localhost:5000/api/todoapi/todos                                  -> 404
//   curl -X POST -H "X-Splicer-Admin: 1" localhost:5000/plugins/TodoApi    -> loads the plug-in again
using System.Reflection;
using EByte.Splicer;
using EByte.Splicer.AspNetCore;

var webApplicationBuilder = WebApplication.CreateBuilder(args);
webApplicationBuilder.Services.AddSplicer().AddPluginControllers();

var webApplication = webApplicationBuilder.Build();
var pluginDirectory = webApplicationBuilder.Configuration["PluginDirectory"]
    ?? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "PluginDirectory").Value!;
var pluginHost = webApplication.Services.GetRequiredService<PluginHost>();

webApplication.MapPluginControllers();
webApplication.MapPluginStaticFiles();

// Demo only: these endpoints have no authentication and are mapped in the Development environment
// only. A real application must protect them like any other administrative API.
if (webApplication.Environment.IsDevelopment())
{
    // A custom header cannot be sent cross-site without a CORS preflight, which this app never allows,
    // so another web page open in the developer's browser cannot load or unload plug-ins.
    var adminRouteGroupBuilder = webApplication.MapGroup("/plugins").AddEndpointFilter((context, next) =>
        context.HttpContext.Request.Headers.ContainsKey("X-Splicer-Admin")
            ? next(context)
            : ValueTask.FromResult<object?>(Results.BadRequest("Send the header X-Splicer-Admin.")));
    adminRouteGroupBuilder.MapGet("/", () => pluginHost.Plugins.Select(p => p.Key));
    adminRouteGroupBuilder.MapPost("/{name}", (string name) =>
    {
        // Only a plain folder name: no path separators or "..", so the folder stays below the plug-in directory.
        if (name != Path.GetFileName(name) || name is "." or "..")
        {
            return Results.BadRequest("Invalid plug-in name.");
        }

        var folder = Path.Combine(pluginDirectory, name);
        if (!Directory.Exists(folder))
        {
            return Results.NotFound($"No plug-in folder '{folder}'.");
        }

        try
        {
            return Results.Ok($"Loaded {pluginHost.Load(folder).Key}.");
        }
        catch (PluginException ex)
        {
            // Also covers a concurrent request that loaded the plug-in first.
            return Results.Conflict(ex.Message);
        }
    });
    adminRouteGroupBuilder.MapDelete("/{key}", async (string key) =>
    {
        UnloadResult unloadResult;
        try
        {
            unloadResult = pluginHost.Unload(key);
        }
        catch (PluginException ex)
        {
            return Results.NotFound(ex.Message);
        }

        // Waiting for the garbage collector blocks a thread, so it runs on the thread pool.
        return await Task.Run(() => unloadResult.WaitForCollection())
            ? Results.Ok($"Unloaded {string.Join(", ", unloadResult.UnloadedPlugins)}; the assemblies are gone from memory.")
            : Results.Ok(string.Join(Environment.NewLine, unloadResult.DiagnoseLeaks()));
    });
}

if (webApplicationBuilder.Configuration["LoadPlugins"] is { } initial)
{
    foreach (var name in initial.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    {
        pluginHost.Load(Path.Combine(pluginDirectory, name));
    }
}

await webApplication.RunAsync();
