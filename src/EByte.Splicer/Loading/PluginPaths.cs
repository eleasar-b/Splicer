namespace EByte.Splicer.Loading;

/// <summary>Normalizes plug-in folder paths so that the same folder always compares equal.</summary>
internal static class PluginPaths
{
    /// <summary>
    /// Gets the comparer for folder paths: case-insensitive on Windows and macOS, whose default file
    /// systems ignore case, case-sensitive elsewhere.
    /// </summary>
    public static StringComparer Comparer { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    /// <summary>Checks whether a normalized folder lies inside another normalized folder.</summary>
    /// <param name="directory">The folder to check.</param>
    /// <param name="root">The possible parent.</param>
    /// <returns>True if <paramref name="directory"/> is below <paramref name="root"/>.</returns>
    public static bool IsInside(string directory, string root)
    {
        return directory.Length > root.Length + 1
               && Comparer.Equals(directory[..root.Length], root)
               && (directory[root.Length] == Path.DirectorySeparatorChar || directory[root.Length] == Path.AltDirectorySeparatorChar);
    }

    /// <summary>
    /// Returns the full path without a trailing separator. Symbolic links are deliberately not
    /// resolved: the path stays the one the caller gave, so a switched link is followed on reload and
    /// a symlinked root still contains its plug-in folders.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <returns>The normalized path.</returns>
    public static string Normalize(string directory)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
    }

    /// <summary>
    /// Lists the plug-in folders below a root folder: its subfolders that contain DLLs. The order is
    /// the file system's.
    /// </summary>
    /// <param name="rootDirectory">The folder that contains one subfolder per plug-in.</param>
    /// <returns>The plug-in folders.</returns>
    public static IEnumerable<string> PluginFolders(string rootDirectory)
    {
        return Directory.EnumerateDirectories(rootDirectory).Where(dir => Directory.EnumerateFiles(dir, "*.dll").Any());
    }
}
