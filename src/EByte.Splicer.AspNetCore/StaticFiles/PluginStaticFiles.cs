using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace EByte.Splicer.AspNetCore.StaticFiles;

/// <summary>
/// Serves the files in each loaded plug-in's <c>wwwroot</c> folder. Follows the plug-in host through
/// its events, so requests never wait for the host's lock, and a plug-in's files are gone (404) as
/// soon as it starts unloading. Only plug-in descriptors are kept: no plug-in objects or types.
/// Warns about invalid paths in a plug-in's <see cref="SplicerWebPluginAttribute"/> when it is loaded.
/// </summary>
internal sealed partial class PluginStaticFiles
{
    private static readonly FileExtensionContentTypeProvider s_contentTypes = new();
    private readonly ConcurrentDictionary<string, PluginDescriptor> _plugins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Initializes a new instance and starts following the plug-in host.</summary>
    /// <param name="host">The plug-in host.</param>
    /// <param name="logger">Gets the warnings about invalid paths.</param>
    public PluginStaticFiles(PluginHost host, ILogger logger)
    {
        host.PluginLoaded += (_, e) =>
        {
            _plugins[e.Plugin.Key] = e.Plugin;
            WarnAboutInvalidPaths(logger, e.Plugin);
        };
        host.PluginUnloading += (_, e) => _plugins.TryRemove(new KeyValuePair<string, PluginDescriptor>(e.Plugin.Key, e.Plugin));
        foreach (var plugin in host.Plugins)
        {
            _plugins.TryAdd(plugin.Key, plugin);
            WarnAboutInvalidPaths(logger, plugin);
            if (!host.IsLoaded(plugin.Key))
            {
                // Unloaded between the list and the line above.
                _plugins.TryRemove(new KeyValuePair<string, PluginDescriptor>(plugin.Key, plugin));
            }
        }
    }

    /// <summary>Serves one file.</summary>
    /// <param name="context">The request.</param>
    /// <param name="plugin">The plug-in key from the URL, in any casing.</param>
    /// <param name="path">The file's path below the plug-in's <c>wwwroot</c> folder.</param>
    /// <returns>The file, or 404.</returns>
    public IResult Serve(HttpContext context, string plugin, string? path)
    {
        if (string.IsNullOrEmpty(path) || !_plugins.TryGetValue(plugin, out var descriptor))
        {
            return Results.NotFound();
        }

        var root = Path.Combine(descriptor.Directory, "wwwroot") + Path.DirectorySeparatorChar;
        var file = new FileInfo(Path.GetFullPath(Path.Combine(root, path)));
        if (!file.FullName.StartsWith(root, StringComparison.Ordinal)
            || !file.Exists
            || !s_contentTypes.TryGetContentType(file.Name, out var contentType))
        {
            // Unknown file types are not served, like the static file middleware does by default.
            return Results.NotFound();
        }

        FileStream stream;
        try
        {
            // Shared for writing and deleting, so that deploying a new version is never blocked by a download.
            stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Results.NotFound();
        }

        // Browsers revalidate every time; the tag changes with each new file, so they never keep old code after a reload.
        context.Response.Headers.CacheControl = "no-cache";
        var tag = new EntityTagHeaderValue($"\"{file.LastWriteTimeUtc.Ticks:x}-{file.Length:x}\"");
        return Results.File(stream, contentType, lastModified: file.LastWriteTimeUtc, entityTag: tag, enableRangeProcessing: true);
    }

    private static void WarnAboutInvalidPaths(ILogger logger, PluginDescriptor plugin)
    {
        foreach (var name in (string[])[nameof(SplicerWebPluginAttribute.FrontendEntry), nameof(SplicerWebPluginAttribute.Icon)])
        {
            if (PluginDescriptorWebExtensions.RawValue(plugin, name) is { } path && PluginDescriptorWebExtensions.WebPath(path) is null)
            {
                LogInvalidPath(logger, plugin.Key, name, path);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plug-in '{PluginKey}': {Property} '{Path}' in [assembly: SplicerWebPlugin] is ignored. It must be a relative path inside wwwroot without '%', '?', '#' or ':', such as 'index.js'.")]
    private static partial void LogInvalidPath(ILogger logger, string pluginKey, string property, string path);
}
