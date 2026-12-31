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

    /// <summary>Loads the plug-in in a folder below the plug-in directory.</summary>
    /// <param name="name">The folder's name.</param>
    /// <returns>200 once loaded; 400 for an invalid name, 404 for a missing folder, 409 when it cannot be loaded.</returns>
    [HttpPost("{name}")]
    public IActionResult Load(string name)
    {
        // Only a plain folder name: no path separators or "..", so the folder stays below the plug-in directory.
        if (name != Path.GetFileName(name) || name is "." or "..")
        {
            return BadRequest("Invalid plug-in name.");
        }

        var folder = Path.Combine(Program.ResolvePluginDirectory(configuration), name);
        if (!Directory.Exists(folder))
        {
            return NotFound($"No plug-in folder '{folder}'.");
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
