// A web API that plug-ins extend at run time.
//
//   dotnet run --project samples/WebHost   (launchSettings.json selects Development, which serves /plugins)
//   curl localhost:5000/api/todoapi/todos          -> [] (appsettings.json loads TodoApi at start)
//   curl localhost:5000/apps/todoapi/index.js      -> the plug-in's frontend entry module
//   curl -X DELETE -H "X-Splicer-Admin: 1" localhost:5000/plugins/TodoApi  -> unloads it and reports whether it left memory
//   curl localhost:5000/api/todoapi/todos                                  -> 404
//   curl -X POST -H "X-Splicer-Admin: 1" localhost:5000/plugins/TodoApi    -> loads the plug-in again
using System.Reflection;
using EByte.Splicer.AspNetCore;

namespace EByte.Splicer.Samples.WebHost;

/// <summary>Starts the web host and loads the plug-ins that the configuration names.</summary>
internal sealed class Program
{
    private Program()
    {
    }

    /// <summary>Runs the web host until it is asked to stop.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>A task that completes when the host has stopped.</returns>
    public static async Task Main(string[] args)
    {
        var webApplicationBuilder = WebApplication.CreateBuilder(args);
        webApplicationBuilder.Services.AddSplicer().AddPluginControllers();

        var webApplication = webApplicationBuilder.Build();
        // Also maps the host's own controllers, such as PluginAdminController.
        webApplication.MapPluginControllers();
        webApplication.MapPluginStaticFiles();

        if (webApplicationBuilder.Configuration["LoadPlugins"] is { } initial)
        {
            var pluginDirectory = ResolvePluginDirectory(webApplication.Configuration);
            var pluginHost = webApplication.Services.GetRequiredService<PluginHost>();
            foreach (var name in initial.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                pluginHost.Load(Path.Combine(pluginDirectory, name));
            }
        }

        await webApplication.RunAsync();
    }

    /// <summary>Returns the folder that holds one subfolder per plug-in.</summary>
    /// <param name="configuration">The configuration, whose <c>PluginDirectory</c> wins over the build's output folder.</param>
    /// <returns>The plug-in directory.</returns>
    public static string ResolvePluginDirectory(IConfiguration configuration)
    {
        return configuration["PluginDirectory"]
            ?? typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "PluginDirectory").Value!;
    }
}
