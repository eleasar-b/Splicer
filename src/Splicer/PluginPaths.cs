namespace Splicer;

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
        => directory.Length > root.Length + 1
           && Comparer.Equals(directory[..root.Length], root)
           && (directory[root.Length] == Path.DirectorySeparatorChar || directory[root.Length] == Path.AltDirectorySeparatorChar);

    /// <summary>
    /// Returns the full path without a trailing separator. If the folder itself is a symbolic link,
    /// its final target is returned.
    /// </summary>
    /// <param name="directory">The folder.</param>
    /// <returns>The normalized path.</returns>
    public static string Normalize(string directory)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        try
        {
            if (new DirectoryInfo(full).ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                full = Path.TrimEndingDirectorySeparator(target.FullName);
            }
        }
        catch (IOException)
        {
            // A broken link is reported later as a missing folder.
        }

        return full;
    }
}
