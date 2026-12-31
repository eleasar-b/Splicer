using Microsoft.AspNetCore.Mvc;

namespace EByte.Splicer.Samples.WebHost;

/// <summary>Lists, loads and unloads plug-ins below <c>/plugins</c>; Development only.</summary>
/// <param name="pluginHost">The plug-in host.</param>
/// <param name="configuration">The configuration, for the plug-in directory.</param>
[ApiController]
[Route("/plugins")]
[DevelopmentAdmin]
public sealed class PluginAdminController(PluginHost pluginHost, IConfiguration configuration) : ControllerBase
{
    /// <summary>Lists the keys of the loaded plug-ins.</summary>
    /// <returns>The keys.</returns>
    [HttpGet]
    public IEnumerable<string> GetAll()
    {
        return pluginHost.Plugins.Select(p => p.Key).ToList();
    }

    /// <summary>Loads the plug-in in a folder of the plug-in directory.</summary>
    /// <param name="name">The folder's name.</param>
    /// <returns>200 once loaded; 404 when the plug-in directory has no such folder, 409 when it cannot be loaded.</returns>
    [HttpPost("{name}")]
    public IActionResult Load(string name)
    {
        // The folder is picked from the directory's own entries, never built from the name, so no
        // name ("..", a path) can reach outside the plug-in directory.
        var pluginDirectory = Program.ResolvePluginDirectory(configuration);
        var folder = Directory.Exists(pluginDirectory)
            ? Directory.EnumerateDirectories(pluginDirectory)
                .FirstOrDefault(d => string.Equals(Path.GetFileName(d), name, StringComparison.Ordinal))
            : null;
        if (folder is null)
        {
            return NotFound($"No plug-in folder of that name in '{pluginDirectory}'.");
        }

        try
        {
            return Ok($"Loaded {pluginHost.Load(folder).Key}.");
        }
        catch (PluginException ex)
        {
            // Also covers a concurrent request that loaded the plug-in first.
            return Conflict(ex.Message);
        }
    }

    /// <summary>Unloads a plug-in and waits until it has left memory.</summary>
    /// <param name="key">The plug-in's key.</param>
    /// <returns>What was unloaded, or why the plug-in is still in memory; 404 for an unknown key.</returns>
    [HttpDelete("{key}")]
    public async Task<IActionResult> Unload(string key)
    {
        UnloadResult unloadResult;
        try
        {
            unloadResult = pluginHost.Unload(key);
        }
        catch (PluginException ex)
        {
            return NotFound(ex.Message);
        }

        // Waiting for the garbage collector blocks a thread, so it runs on the thread pool.
        return await Task.Run(() => unloadResult.WaitForCollection())
            ? Ok($"Unloaded {string.Join(", ", unloadResult.UnloadedPlugins)}; the assemblies are gone from memory.")
            : Ok(string.Join(Environment.NewLine, unloadResult.DiagnoseLeaks()));
    }
}
