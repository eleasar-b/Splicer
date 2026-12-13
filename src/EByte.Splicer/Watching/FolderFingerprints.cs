using EByte.Splicer.Loading;

namespace EByte.Splicer.Watching;

/// <summary>
/// Remembers the state of the files that matter for loading each plug-in folder (name, size, last
/// write time), so that a rescan after lost watcher events reloads only the folders that changed.
/// Not thread-safe; <see cref="PluginWatcher"/> uses it from one thread at a time.
/// </summary>
internal sealed class FolderFingerprints
{
    private static readonly string[] _relevantSuffixes = [".dll", ".so", ".dylib", ".pdb", ".deps.json", ".runtimeconfig.json"];

    private readonly Dictionary<string, string> _known = new(PluginPaths.Comparer);

    /// <summary>Checks whether a file can change what a plug-in folder loads; data files cannot.</summary>
    /// <param name="path">The file path.</param>
    /// <returns>True for assemblies, native libraries, symbols and runtime configuration files.</returns>
    public static bool IsRelevant(string path)
    {
        return _relevantSuffixes.Any(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Remembers the current state of a folder.</summary>
    /// <param name="folder">The plug-in folder.</param>
    public void Remember(string folder)
    {
        _known[folder] = Compute(folder);
    }

    /// <summary>Checks whether a folder differs from its remembered state.</summary>
    /// <param name="folder">The plug-in folder.</param>
    /// <returns>True if it changed, was never remembered or cannot be read (the reload then retries and reports it).</returns>
    public bool HasChanged(string folder)
    {
        try
        {
            return !_known.TryGetValue(folder, out var known) || known != Compute(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string Compute(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return "";
        }

        var files = new DirectoryInfo(folder)
            .EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => IsRelevant(f.Name))
            .Select(f => $"{Path.GetRelativePath(folder, f.FullName)}|{f.Length}|{f.LastWriteTimeUtc.Ticks}")
            .Order(StringComparer.Ordinal);
        return string.Join('\n', files);
    }
}
