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
    private static readonly FileExtensionContentTypeProvider _fileExtensionContentTypeProvider = new();
    private readonly ConcurrentDictionary<string, PluginDescriptor> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance and starts following the plug-in host.</summary>
    /// <param name="pluginHost">The plug-in host.</param>
    /// <param name="logger">Gets the warnings about invalid paths.</param>
    public PluginStaticFiles(PluginHost pluginHost, ILogger logger)
    {
        _logger = logger;
        pluginHost.PluginLoaded += OnPluginLoaded;
        pluginHost.PluginUnloading += (_, e) => _plugins.TryRemove(new KeyValuePair<string, PluginDescriptor>(e.Plugin.Key, e.Plugin));
        foreach (var pluginDescriptor in pluginHost.Plugins)
        {
            _plugins.TryAdd(pluginDescriptor.Key, pluginDescriptor);
            WarnAboutInvalidPaths(logger, pluginDescriptor);
            if (!pluginHost.IsLoaded(pluginDescriptor.Key))
            {
                // Unloaded between the list and the line above.
                _plugins.TryRemove(new KeyValuePair<string, PluginDescriptor>(pluginDescriptor.Key, pluginDescriptor));
            }
        }
    }

    private void OnPluginLoaded(object? sender, PluginEventArgs e)
    {
        _plugins[e.Plugin.Key] = e.Plugin;
        WarnAboutInvalidPaths(_logger, e.Plugin);
    }

    /// <summary>Serves one file.</summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="plugin">The plug-in key from the URL, in any casing.</param>
    /// <param name="path">The file's path below the plug-in's <c>wwwroot</c> folder.</param>
    /// <returns>The file, or 404.</returns>
    public IResult Serve(HttpContext httpContext, string plugin, string? path)
    {
        if (string.IsNullOrEmpty(path) || !_plugins.TryGetValue(plugin, out var pluginDescriptor))
        {
            return Results.NotFound();
        }

        var root = Path.Combine(pluginDescriptor.Directory, "wwwroot") + Path.DirectorySeparatorChar;
        var fileInfo = new FileInfo(Path.GetFullPath(Path.Combine(root, path)));
        if (!fileInfo.FullName.StartsWith(root, StringComparison.Ordinal)
            || !fileInfo.Exists
            || !_fileExtensionContentTypeProvider.TryGetContentType(fileInfo.Name, out var contentType))
        {
            // Unknown file types are not served, like the static file middleware does by default.
            return Results.NotFound();
        }

        FileStream fileStream;
        try
        {
            // Shared for writing and deleting, so that deploying a new version is never blocked by a download.
            fileStream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Results.NotFound();
        }

        // Browsers revalidate every time; the tag changes with each new file, so they never keep old code after a reload.
        httpContext.Response.Headers.CacheControl = "no-cache";
        var entityTagHeaderValue = new EntityTagHeaderValue($"\"{fileInfo.LastWriteTimeUtc.Ticks:x}-{fileInfo.Length:x}\"");
        return Results.File(fileStream, contentType, lastModified: fileInfo.LastWriteTimeUtc, entityTag: entityTagHeaderValue, enableRangeProcessing: true);
    }

    private static void WarnAboutInvalidPaths(ILogger logger, PluginDescriptor pluginDescriptor)
    {
        foreach (var name in (string[])[nameof(SplicerWebPluginAttribute.FrontendEntry), nameof(SplicerWebPluginAttribute.Icon)])
        {
            if (PluginDescriptorWebExtensions.RawValue(pluginDescriptor, name) is { } path && PluginDescriptorWebExtensions.WebPath(path) is null)
            {
                LogInvalidPath(logger, pluginDescriptor.Key, name, path);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plug-in '{PluginKey}': {Property} '{Path}' in [assembly: SplicerWebPlugin] is ignored. It must be a relative path inside wwwroot without '%', '?', '#' or ':', such as 'index.js'.")]
    private static partial void LogInvalidPath(ILogger logger, string pluginKey, string property, string path);
}
